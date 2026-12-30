using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using PitWall.Contracts;
using PitWall.Core;

namespace PitWall.Server.Realtime;

public sealed class LiveTicketService(IDataClock clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _tickets = new(StringComparer.Ordinal);
    private readonly IDataClock _clock = clock;

    public LiveTicketResponse Issue()
    {
        var now = _clock.UtcNow;
        foreach (var expired in _tickets.Where(item => item.Value <= now).Select(item => item.Key).ToArray())
        {
            _tickets.TryRemove(expired, out _);
        }

        var ticket = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var expires = now + Lifetime;
        _tickets[ticket] = expires;
        return new LiveTicketResponse(ticket, expires);
    }

    public bool TryConsume(string? ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket) || !_tickets.TryRemove(ticket, out var expires))
        {
            return false;
        }

        return expires > _clock.UtcNow;
    }
}

