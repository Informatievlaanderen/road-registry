namespace RoadRegistry.BackOffice.Api.Tests.Infrastructure;

using System.Collections.Generic;
using System.Text.Json;
using FluentAssertions;
using Hosts.Infrastructure.Modules;

public class PostPolicyTests
{
    private static readonly DateTime Expiration = new(2026, 12, 7, 12, 30, 0, DateTimeKind.Utc);

    private static readonly IList<ExactMatchCondition> Conditions =
    [
        new ExactMatchCondition("key", "upload/abc"),
        new ExactMatchCondition("bucket", "jobs")
    ];

    [Fact]
    public void WithoutMaxContentLength_ThenOnlyTheExactMatches()
    {
        var json = JsonSerializer.Serialize(new PostPolicy(Expiration, Conditions), AmazonS3SerializerContext.Default.PostPolicy);

        json.Should().Be("""{"expiration":"2026-12-07T12:30:00Z","conditions":[{"key":"upload/abc"},{"bucket":"jobs"}]}""");
    }

    [Fact]
    public void WithMaxContentLength_ThenAContentLengthRange()
    {
        var json = JsonSerializer.Serialize(new PostPolicy(Expiration, Conditions, 1024), AmazonS3SerializerContext.Default.PostPolicy);

        json.Should().Be("""{"expiration":"2026-12-07T12:30:00Z","conditions":[{"key":"upload/abc"},{"bucket":"jobs"},["content-length-range",0,1024]]}""");
    }
}
