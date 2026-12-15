namespace RoadRegistry.BackOffice.Bff.Tests;

using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Authentication;
using Configuration;
using FluentAssertions;
using Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Moq;
using Sessions;

public class DynamoDbSessionStoreTests
{
    private const string Table = "bff-sessions";

    private readonly FakeDynamoDb _dynamoDb = new();
    private readonly TestTimeProvider _time = new();
    private readonly DynamoDbSessionStore _store;

    public DynamoDbSessionStoreTests()
    {
        _store = new DynamoDbSessionStore(
            _dynamoDb.Object,
            new EphemeralDataProtectionProvider(),
            Options.Create(new BffSessionOptions { DynamoDb = { TableName = Table } }),
            _time);
    }

    [Fact]
    public async Task ASession_ComesBackAsItWasStored()
    {
        var session = Session();
        var expiresAt = _time.GetUtcNow().AddMinutes(60);

        await _store.CreateAsync(session, expiresAt, CancellationToken.None);
        var stored = await _store.GetAsync(session.Id, CancellationToken.None);

        stored.Should().NotBeNull();
        stored!.Session.Should().BeEquivalentTo(session);
        stored.ExpiresAt.Should().BeCloseTo(expiresAt, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task TheTable_HoldsNeitherTheSessionIdNorAToken_InAReadableForm()
    {
        var session = Session();

        await _store.CreateAsync(session, _time.GetUtcNow().AddMinutes(60), CancellationToken.None);

        var item = _dynamoDb.Items.Values.Single();
        var everything = string.Join("|", item.Values.Select(x => x.S ?? x.N));
        everything.Should().NotContain(session.Id);
        everything.Should().NotContain(session.AccessToken);
        everything.Should().NotContain(session.RefreshToken);
        everything.Should().NotContain(session.Subject);
        item[DynamoDbSessionStore.ExpiresAtAttribute].N.Should().Be(_time.GetUtcNow().AddMinutes(60).ToUnixTimeSeconds().ToString());
    }

    [Fact]
    public async Task ASession_PastItsEnd_IsGone_EvenWhileTheTableStillHasIt()
    {
        var session = Session();
        await _store.CreateAsync(session, _time.GetUtcNow().AddMinutes(60), CancellationToken.None);

        _time.Advance(TimeSpan.FromMinutes(61));

        (await _store.GetAsync(session.Id, CancellationToken.None)).Should().BeNull();
        _dynamoDb.Items.Should().HaveCount(1, "the table removes it later, by its TTL");
    }

    [Fact]
    public async Task Extend_MovesTheEnd_AndLeavesTheContentAlone()
    {
        var session = Session();
        await _store.CreateAsync(session, _time.GetUtcNow().AddMinutes(60), CancellationToken.None);
        var dataBefore = _dynamoDb.Items.Values.Single()[DynamoDbSessionStore.DataAttribute].S;

        var extended = await _store.ExtendAsync(session.Id, _time.GetUtcNow().AddMinutes(120), CancellationToken.None);

        extended.Should().BeTrue();
        _dynamoDb.Items.Values.Single()[DynamoDbSessionStore.DataAttribute].S.Should().Be(dataBefore);
        (await _store.GetAsync(session.Id, CancellationToken.None))!.ExpiresAt
            .Should().BeCloseTo(_time.GetUtcNow().AddMinutes(120), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Update_ReplacesTheContent_AndLeavesTheEndAlone()
    {
        var session = Session();
        var expiresAt = _time.GetUtcNow().AddMinutes(60);
        await _store.CreateAsync(session, expiresAt, CancellationToken.None);

        var updated = await _store.UpdateAsync(session with { AccessToken = "renewed" }, CancellationToken.None);

        updated.Should().BeTrue();
        var stored = await _store.GetAsync(session.Id, CancellationToken.None);
        stored!.Session.AccessToken.Should().Be("renewed");
        stored.ExpiresAt.Should().BeCloseTo(expiresAt, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task UpdateAndExtend_DoNotBringBackASessionThatWasDeleted()
    {
        var session = Session();
        await _store.CreateAsync(session, _time.GetUtcNow().AddMinutes(60), CancellationToken.None);
        await _store.DeleteAsync(session.Id, CancellationToken.None);

        var updated = await _store.UpdateAsync(session, CancellationToken.None);
        var extended = await _store.ExtendAsync(session.Id, _time.GetUtcNow().AddMinutes(120), CancellationToken.None);

        updated.Should().BeFalse();
        extended.Should().BeFalse();
        _dynamoDb.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task ASession_WrittenWithAKeyThisInstanceDoesNotHave_IsTreatedAsAbsent()
    {
        var session = Session();
        var otherInstance = new DynamoDbSessionStore(
            _dynamoDb.Object,
            new EphemeralDataProtectionProvider(),
            Options.Create(new BffSessionOptions { DynamoDb = { TableName = Table } }),
            _time);
        await otherInstance.CreateAsync(session, _time.GetUtcNow().AddMinutes(60), CancellationToken.None);

        (await _store.GetAsync(session.Id, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public void DataProtectionKeys_AreSharedThroughTheTable_AndAreNotTouchedByTheTtl()
    {
        var options = Options.Create(new BffSessionOptions { DynamoDb = { TableName = Table } });
        var first = new DynamoDbDataProtectionKeyRepository(_dynamoDb.Object, options);
        var second = new DynamoDbDataProtectionKeyRepository(_dynamoDb.Object, options);

        first.GetAllElements().Should().BeEmpty();
        first.StoreElement(new XElement("key", new XAttribute("id", "1")), "key-1");
        first.StoreElement(new XElement("key", new XAttribute("id", "2")), "key-2");

        second.GetAllElements().Select(x => x.Attribute("id")!.Value).Should().BeEquivalentTo("1", "2");
        var item = _dynamoDb.Items[DynamoDbDataProtectionKeyRepository.ItemKey];
        item.Keys.Should().NotContain(DynamoDbSessionStore.ExpiresAtAttribute);
    }

    private static BffSession Session() => new()
    {
        Id = "the-session-id-in-the-cookie",
        Subject = "user-1",
        Claims = [new SessionClaim("given_name", "Rita"), new SessionClaim("dv_wegenregister", "DVWegenregister-editeerder:OVO002949")],
        AccessToken = "access-token-1",
        AccessTokenExpiresAt = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero),
        RefreshToken = "refresh-token-1",
        ApiToken = new ApiToken("JwtBearer", "api-token", new DateTimeOffset(2030, 1, 1, 11, 30, 0, TimeSpan.Zero)),
        CreatedAt = new DateTimeOffset(2030, 1, 1, 11, 0, 0, TimeSpan.Zero)
    };

    /// <summary>A table in memory, with the four calls the store makes and the condition it puts on an update.</summary>
    private sealed class FakeDynamoDb
    {
        private readonly Mock<IAmazonDynamoDB> _mock = new(MockBehavior.Strict);

        public FakeDynamoDb()
        {
            _mock.Setup(x => x.PutItemAsync(It.IsAny<PutItemRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((PutItemRequest request, CancellationToken _) =>
                {
                    request.TableName.Should().Be(Table);
                    Items[request.Item[DynamoDbSessionStore.KeyAttribute].S] = new Dictionary<string, AttributeValue>(request.Item);
                    return new PutItemResponse();
                });

            _mock.Setup(x => x.GetItemAsync(It.IsAny<GetItemRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((GetItemRequest request, CancellationToken _) =>
                {
                    request.ConsistentRead.Should().BeTrue();
                    return new GetItemResponse { Item = Items.GetValueOrDefault(request.Key[DynamoDbSessionStore.KeyAttribute].S) };
                });

            _mock.Setup(x => x.UpdateItemAsync(It.IsAny<UpdateItemRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((UpdateItemRequest request, CancellationToken _) =>
                {
                    var key = request.Key[DynamoDbSessionStore.KeyAttribute].S;
                    if (!Items.TryGetValue(key, out var item))
                    {
                        if (request.ConditionExpression == "attribute_exists(#key)")
                        {
                            throw new ConditionalCheckFailedException("The conditional request failed");
                        }

                        item = new Dictionary<string, AttributeValue> { [DynamoDbSessionStore.KeyAttribute] = new() { S = key } };
                        Items[key] = item;
                    }

                    var attribute = request.ExpressionAttributeNames[request.UpdateExpression.Split(' ')[1]];
                    item[attribute] = request.ExpressionAttributeValues[":value"];
                    return new UpdateItemResponse();
                });

            _mock.Setup(x => x.DeleteItemAsync(It.IsAny<DeleteItemRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((DeleteItemRequest request, CancellationToken _) =>
                {
                    Items.Remove(request.Key[DynamoDbSessionStore.KeyAttribute].S);
                    return new DeleteItemResponse();
                });
        }

        public Dictionary<string, Dictionary<string, AttributeValue>> Items { get; } = new();
        public IAmazonDynamoDB Object => _mock.Object;
    }
}

public class ConfigurationTests
{
    [Theory]
    [InlineData("Portal:BaseUrl", "", "Portal:BaseUrl")]
    [InlineData("Portal:BaseUrl", "portal.test", "Portal:BaseUrl")]
    [InlineData("Portal:DefaultReturnPath", "//evil.test", "Portal:DefaultReturnPath")]
    [InlineData("IdentityProvider:Authority", "", "IdentityProvider:Authority")]
    [InlineData("IdentityProvider:ClientSecret", "", "IdentityProvider:ClientSecret")]
    [InlineData("IdentityProvider:Scopes:0", "profile", "openid")]
    [InlineData("Session:LifetimeInMinutes", "0", "Session:LifetimeInMinutes")]
    [InlineData("ApiToken:RoadRegistryJwt:SharedSigningKey", "", "ApiToken:RoadRegistryJwt:SharedSigningKey")]
    [InlineData("ApiToken:RoadRegistryJwt:SharedSigningKey", "too-short-for-hs256", "at least 32 bytes")]
    [InlineData("ApiToken:RoadRegistryJwt:ExpiresInMinutes", "0", "ApiToken:RoadRegistryJwt:ExpiresInMinutes")]
    [InlineData("ApiToken:Mode", "TokenExchange", "ApiToken:TokenExchange")]
    [InlineData("PublicApi:BaseUrl", "", "PublicApi:BaseUrl")]
    [InlineData("PublicApi:AllowedPathPrefixes:0", "v2/wegen", "PublicApi:AllowedPathPrefixes")]
    [InlineData("PublicApi:AllowedPathPrefixes:0", "/", "PublicApi:AllowedPathPrefixes")]
    [InlineData("Bff:PublicBaseUrl", "bff.test", "Bff:PublicBaseUrl")]
    public async Task ASettingThatIsMissingOrWrong_StopsTheBffAtStartup_NamingTheSetting(string key, string value, string expectedInMessage)
    {
        var start = () => BffTestHost.StartAsync(settings => settings[key] = value);

        (await start.Should().ThrowAsync<OptionsValidationException>())
            .Which.Message.Should().Contain(expectedInMessage);
    }

    [Fact]
    public async Task WithDynamoDbAsStore_TheTableMustBeNamed()
    {
        var start = () => BffTestHost.StartAsync(settings => settings["Session:Store"] = "DynamoDb");

        (await start.Should().ThrowAsync<OptionsValidationException>())
            .Which.Message.Should().Contain("Session:DynamoDb:TableName");
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/extracten", true)]
    [InlineData("/extracten/1?tab=upload#top", true)]
    [InlineData("//evil.test", false)]
    [InlineData("/\\evil.test", false)]
    [InlineData("/a\\b", false)]
    [InlineData("/a\nb", false)]
    [InlineData("https://evil.test", false)]
    [InlineData("extracten", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ReturnPath_IsSafe(string? path, bool expected)
    {
        ReturnPath.IsSafe(path).Should().Be(expected);
    }
}
