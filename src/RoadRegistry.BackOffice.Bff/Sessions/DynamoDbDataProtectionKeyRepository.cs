namespace RoadRegistry.BackOffice.Bff.Sessions;

using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Configuration;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Options;

/// <summary>
/// Keeps the keys that encrypt the session cookie and the stored tokens in the sessions table, in one item of its own.
/// </summary>
/// <remarks>
/// By default every instance makes its own keys and keeps them on its own disk. A cookie written by one instance is
/// then unreadable for the other, which logs a user out whenever a deploy or a restart moves them. The item has no
/// <c>ExpiresAt</c>, so the TTL of the table leaves it alone.
/// </remarks>
public sealed class DynamoDbDataProtectionKeyRepository : IXmlRepository
{
    // Cannot collide with a session: those are keyed by a hash, 43 characters of base64url.
    public const string ItemKey = "dataprotection-keys";
    private const string KeyAttributePrefix = "Key_";

    private readonly IAmazonDynamoDB _dynamoDb;
    private readonly string _tableName;

    public DynamoDbDataProtectionKeyRepository(IAmazonDynamoDB dynamoDb, IOptions<BffSessionOptions> options)
    {
        _dynamoDb = dynamoDb;
        _tableName = options.Value.DynamoDb.TableName;
    }

    // The interface is synchronous. It is called when the BFF starts and when a key is renewed (every 90 days), never
    // while handling a request.
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        var response = _dynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = _tableName,
            Key = Key(),
            ConsistentRead = true
        }).GetAwaiter().GetResult();

        var elements = new List<XElement>();
        if (response.Item is null)
        {
            return elements;
        }

        foreach (var (name, value) in response.Item)
        {
            if (name.StartsWith(KeyAttributePrefix, StringComparison.Ordinal) && !string.IsNullOrEmpty(value.S))
            {
                elements.Add(XElement.Parse(value.S));
            }
        }

        return elements;
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        _dynamoDb.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = _tableName,
            Key = Key(),
            UpdateExpression = "SET #key = :value",
            ExpressionAttributeNames = new Dictionary<string, string>
            {
                ["#key"] = KeyAttributePrefix + friendlyName
            },
            ExpressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                [":value"] = new() { S = element.ToString(SaveOptions.DisableFormatting) }
            }
        }).GetAwaiter().GetResult();
    }

    private static Dictionary<string, AttributeValue> Key()
    {
        return new Dictionary<string, AttributeValue>
        {
            [DynamoDbSessionStore.KeyAttribute] = new() { S = ItemKey }
        };
    }
}
