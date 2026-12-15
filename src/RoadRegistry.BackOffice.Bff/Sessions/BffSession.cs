namespace RoadRegistry.BackOffice.Bff.Sessions;

using System;
using System.Collections.Generic;

/// <summary>A claim of the user as ACM/IDM gave it in the ID token.</summary>
public sealed record SessionClaim(string Type, string Value, string? ValueType = null);

/// <summary>The token the BFF adds to a call it sends on to the API.</summary>
public sealed record ApiToken(string Scheme, string Value, DateTimeOffset ExpiresAt);

/// <summary>
/// Everything the BFF keeps for a logged in user. None of it ever reaches the browser: the browser only holds a
/// cookie with <see cref="Id"/> in it.
/// </summary>
public sealed record BffSession
{
    public required string Id { get; init; }
    public required string Subject { get; init; }
    public required IReadOnlyList<SessionClaim> Claims { get; init; }
    public required string AccessToken { get; init; }
    public required DateTimeOffset AccessTokenExpiresAt { get; init; }
    public string? RefreshToken { get; init; }
    public ApiToken? ApiToken { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}

public sealed record StoredSession(BffSession Session, DateTimeOffset ExpiresAt);
