namespace RoadRegistry.BackOffice.Bff.Sessions;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

/// <summary>
/// One item per session: <c>SessionId</c> (partition key), <c>Data</c> and <c>ExpiresAt</c> (the TTL attribute, in
/// seconds since the epoch).
/// </summary>
/// <remarks>
/// Two things keep a read of the table from being enough to take over a session. The key is a hash of the session id,
/// not the id the cookie carries; and <c>Data</c> - the tokens - is encrypted with a key the table does not hold in a
/// readable form for anyone but the BFF.
/// </remarks>
public sealed class DynamoDbSessionStore : ISessionStore
{
    public const string KeyAttribute = "SessionId";
    public const string DataAttribute = "Data";
    public const string ExpiresAtAttribute = "ExpiresAt";

    private const string DataProtectionPurpose = "RoadRegistry.BackOffice.Bff.Sessions.v1";

    private readonly IAmazonDynamoDB _dynamoDb;
    private readonly IDataProtector _protector;
    private readonly TimeProvider _timeProvider;
    private readonly string _tableName;

    public DynamoDbSessionStore(
        IAmazonDynamoDB dynamoDb,
        IDataProtectionProvider dataProtectionProvider,
        IOptions<BffSessionOptions> options,
        TimeProvider timeProvider)
    {
        _dynamoDb = dynamoDb;
        _protector = dataProtectionProvider.CreateProtector(DataProtectionPurpose);
        _timeProvider = timeProvider;
        _tableName = options.Value.DynamoDb.TableName;
    }

    public async Task CreateAsync(BffSession session, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        await _dynamoDb.PutItemAsync(new PutItemRequest
        {
            TableName = _tableName,
            Item = new Dictionary<string, AttributeValue>
            {
                [KeyAttribute] = new() { S = HashSessionId(session.Id) },
                [DataAttribute] = new() { S = Protect(session) },
                [ExpiresAtAttribute] = ToAttribute(expiresAt)
            }
        }, cancellationToken);
    }

    public async Task<StoredSession?> GetAsync(string sessionId, CancellationToken cancellationToken)
    {
        var response = await _dynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = _tableName,
            Key = Key(sessionId),
            // A session written by one request must be seen by the next, also when that one lands on another instance.
            ConsistentRead = true
        }, cancellationToken);

        if (response.Item is null
            || !response.Item.TryGetValue(DataAttribute, out var data)
            || !response.Item.TryGetValue(ExpiresAtAttribute, out var expiresAtValue)
            || !long.TryParse(expiresAtValue.N, NumberStyles.Integer, CultureInfo.InvariantCulture, out var expiresAtSeconds))
        {
            return null;
        }

        // DynamoDB removes an item some time after its TTL has passed, not at that moment.
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(expiresAtSeconds);
        if (expiresAt <= _timeProvider.GetUtcNow())
        {
            return null;
        }

        var session = Unprotect(data.S);
        return session is null ? null : new StoredSession(session with { Id = sessionId }, expiresAt);
    }

    public Task<bool> UpdateAsync(BffSession session, CancellationToken cancellationToken)
    {
        return UpdateAttributeAsync(session.Id, DataAttribute, new AttributeValue { S = Protect(session) }, cancellationToken);
    }

    public Task<bool> ExtendAsync(string sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        return UpdateAttributeAsync(sessionId, ExpiresAtAttribute, ToAttribute(expiresAt), cancellationToken);
    }

    public async Task DeleteAsync(string sessionId, CancellationToken cancellationToken)
    {
        await _dynamoDb.DeleteItemAsync(new DeleteItemRequest
        {
            TableName = _tableName,
            Key = Key(sessionId)
        }, cancellationToken);
    }

    private async Task<bool> UpdateAttributeAsync(string sessionId, string attribute, AttributeValue value, CancellationToken cancellationToken)
    {
        try
        {
            await _dynamoDb.UpdateItemAsync(new UpdateItemRequest
            {
                TableName = _tableName,
                Key = Key(sessionId),
                UpdateExpression = "SET #attribute = :value",
                // Without this an update would create the item again after a logout removed it.
                ConditionExpression = "attribute_exists(#key)",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#attribute"] = attribute,
                    ["#key"] = KeyAttribute
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":value"] = value
                }
            }, cancellationToken);
            return true;
        }
        catch (ConditionalCheckFailedException)
        {
            return false;
        }
    }

    private static Dictionary<string, AttributeValue> Key(string sessionId)
    {
        return new Dictionary<string, AttributeValue>
        {
            [KeyAttribute] = new() { S = HashSessionId(sessionId) }
        };
    }

    internal static string HashSessionId(string sessionId)
    {
        return WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(sessionId)));
    }

    private static AttributeValue ToAttribute(DateTimeOffset expiresAt)
    {
        return new AttributeValue { N = expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) };
    }

    private string Protect(BffSession session)
    {
        return _protector.Protect(JsonSerializer.Serialize(session));
    }

    private BffSession? Unprotect(string data)
    {
        try
        {
            return JsonSerializer.Deserialize<BffSession>(_protector.Unprotect(data));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            // Written with a key this instance no longer has, or in a shape it no longer reads: the user logs in again.
            return null;
        }
    }
}
