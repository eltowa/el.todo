using System.Collections.Concurrent;

namespace Api.Infrastructure.Identity;

public sealed class AuthRequestLimiter
{
    private readonly ConcurrentDictionary<string, (DateTimeOffset WindowStarted, int Count)> _requests = new();
    private readonly TimeProvider _timeProvider;

    public AuthRequestLimiter(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public bool TryAcquire(string ipAddress, string email, string scope)
    {
        string key = $"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}";
        DateTimeOffset now = _timeProvider.GetUtcNow();
        var state = _requests.AddOrUpdate(key,
            _ => (now, 1),
            (_, previous) =>
            {
                if (now - previous.WindowStarted >= TimeSpan.FromMinutes(1))
                    return (now, 1);
                return (previous.WindowStarted, previous.Count + 1);
            });
        return state.Count <= 5;
    }

    public int RetryAfterSeconds(string ipAddress, string email, string scope)
    {
        string key = $"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}";
        if (!_requests.TryGetValue(key, out var state)) return 60;
        return Math.Max(1, (int)Math.Ceiling(60 - (_timeProvider.GetUtcNow() - state.WindowStarted).TotalSeconds));
    }

    public void Reset(string ipAddress, string email, string scope)
    {
        _requests.TryRemove($"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}", out _);
    }

    public void ResetEmail(string email, string scope)
    {
        string suffix = $"|{scope}|{email.Trim().ToLowerInvariant()}";
        foreach (string key in _requests.Keys.Where(key => key.EndsWith(suffix, StringComparison.Ordinal)))
            _requests.TryRemove(key, out _);
    }
}
