namespace RoadRegistry.BackOffice.Bff.Sessions;

using System;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Where the sessions live. Outside the BFF itself, so a restart or a deploy - where two instances run side by side -
/// does not log everyone out.
/// </summary>
/// <remarks>
/// The end of a session and its content are written separately on purpose. Both change while requests of the same
/// user are in flight: one request moves the end of the session forward while another has just renewed the tokens.
/// Written as one whole, the first would put the old tokens back.
/// </remarks>
public interface ISessionStore
{
    Task CreateAsync(BffSession session, DateTimeOffset expiresAt, CancellationToken cancellationToken);

    /// <returns><c>null</c> when there is no such session, or it has ended.</returns>
    Task<StoredSession?> GetAsync(string sessionId, CancellationToken cancellationToken);

    /// <summary>Replaces the content of a session, leaving its end untouched.</summary>
    /// <returns><c>false</c> when the session no longer exists: a logout must not be undone by a late write.</returns>
    Task<bool> UpdateAsync(BffSession session, CancellationToken cancellationToken);

    /// <summary>Moves the end of a session, leaving its content untouched.</summary>
    Task<bool> ExtendAsync(string sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken);

    Task DeleteAsync(string sessionId, CancellationToken cancellationToken);
}
