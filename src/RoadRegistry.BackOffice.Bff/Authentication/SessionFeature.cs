namespace RoadRegistry.BackOffice.Bff.Authentication;

using Microsoft.AspNetCore.Http;
using Sessions;

/// <summary>The session of the request, as read from the store while its cookie was checked.</summary>
public sealed record SessionFeature(StoredSession Stored)
{
    public BffSession Session => Stored.Session;
}

public static class SessionHttpContextExtensions
{
    public static SessionFeature? GetSession(this HttpContext httpContext)
    {
        return httpContext.Features.Get<SessionFeature>();
    }
}
