namespace RoadRegistry.BackOffice.Bff.Sessions;

using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

/// <summary>For local development and tests only: the sessions are gone when the process stops.</summary>
public sealed class InMemorySessionStore : ISessionStore
{
    private readonly ConcurrentDictionary<string, StoredSession> _sessions = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;

    public InMemorySessionStore(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public int Count => _sessions.Count;

    public Task CreateAsync(BffSession session, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        _sessions[session.Id] = new StoredSession(session, expiresAt);
        return Task.CompletedTask;
    }

    public Task<StoredSession?> GetAsync(string sessionId, CancellationToken cancellationToken)
    {
        if (_sessions.TryGetValue(sessionId, out var stored) && stored.ExpiresAt > _timeProvider.GetUtcNow())
        {
            return Task.FromResult<StoredSession?>(stored);
        }

        return Task.FromResult<StoredSession?>(null);
    }

    public Task<bool> UpdateAsync(BffSession session, CancellationToken cancellationToken)
    {
        while (_sessions.TryGetValue(session.Id, out var current))
        {
            if (_sessions.TryUpdate(session.Id, current with { Session = session }, current))
            {
                return Task.FromResult(true);
            }
        }

        return Task.FromResult(false);
    }

    public Task<bool> ExtendAsync(string sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        while (_sessions.TryGetValue(sessionId, out var current))
        {
            if (_sessions.TryUpdate(sessionId, current with { ExpiresAt = expiresAt }, current))
            {
                return Task.FromResult(true);
            }
        }

        return Task.FromResult(false);
    }

    public Task DeleteAsync(string sessionId, CancellationToken cancellationToken)
    {
        _sessions.TryRemove(sessionId, out _);
        return Task.CompletedTask;
    }
}
