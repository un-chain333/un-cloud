using Cloud.Core.Security;

namespace Cloud.Core.Pairing;

public sealed record PairingTicket(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// One-time, short-lived pairing tokens. Only one is valid at a time and only
/// its hash is kept, in memory: a restart invalidates it.
/// </summary>
public sealed class PairingService(TimeProvider? time = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly Lock _gate = new();
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private (string Hash, DateTimeOffset ExpiresAt)? _current;

    public PairingTicket Issue()
    {
        var ticket = new PairingTicket(Secrets.NewToken(), _time.GetUtcNow() + Lifetime);
        lock (_gate) _current = (Secrets.Hash(ticket.Token), ticket.ExpiresAt);
        return ticket;
    }

    public void Cancel()
    {
        lock (_gate) _current = null;
    }

    public bool TryConsume(string? token)
    {
        if (string.IsNullOrEmpty(token)) return false;
        lock (_gate)
        {
            if (_current is not { } current || _time.GetUtcNow() >= current.ExpiresAt) return false;
            if (!Secrets.Matches(token, current.Hash)) return false;
            _current = null;
            return true;
        }
    }
}
