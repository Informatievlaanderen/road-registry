namespace RoadRegistry.BackOffice.Bff.Tests.Infrastructure;

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;

public sealed record ForwardedRequest(HttpMethod Method, string Host, string PathAndQuery, IReadOnlyDictionary<string, string> Headers, string Body);

/// <summary>Stands in for the API behind the BFF and remembers what arrived there.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    public const string BaseUrl = "https://api.test";

    public ConcurrentQueue<ForwardedRequest> Requests { get; } = new();

    public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json")
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = request.Headers
            .Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
            .ToDictionary(x => x.Key, x => string.Join(",", x.Value), StringComparer.OrdinalIgnoreCase);
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);

        Requests.Enqueue(new ForwardedRequest(request.Method, request.RequestUri!.Host, request.RequestUri.PathAndQuery, headers, body));

        return Respond(request);
    }
}
