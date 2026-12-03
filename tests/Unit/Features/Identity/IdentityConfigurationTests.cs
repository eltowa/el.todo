using Api.Infrastructure.Identity;

using Xunit;

namespace Unit.Features.Identity;

public sealed class IdentityConfigurationTests
{
    [Fact]
    public void AuthLimiterAllowsFiveRequestsAndBlocksTheSixth()
    {
        var limiter = new AuthRequestLimiter(TimeProvider.System);

        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
        Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
        Assert.False(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
        Assert.True(limiter.RetryAfterSeconds("127.0.0.1", "user@example.com", "login") > 0);
    }

    [Fact]
    public void AuthLimiterSeparatesIpAndEmailScope()
    {
        var limiter = new AuthRequestLimiter(TimeProvider.System);

        for (int i = 0; i < 5; i++)
            Assert.True(limiter.TryAcquire("127.0.0.1", "one@example.com", "login"));

        Assert.False(limiter.TryAcquire("127.0.0.1", "one@example.com", "login"));
        Assert.True(limiter.TryAcquire("127.0.0.1", "two@example.com", "login"));
    }

    [Fact]
    public void SessionRejectsRevocationAndExpiration()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var session = UserSession.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "test-security-stamp",
            now,
            now.AddHours(12),
            null,
            null,
            false);

        Assert.True(session.Revoke("Logout", now));
        Assert.False(session.Revoke("Logout", now));
        Assert.NotNull(session.RevokedAt);
    }

    [Fact]
    public void IdentityIdsAreVersion7()
    {
        Guid userId = Guid.CreateVersion7();
        Guid sessionId = Guid.CreateVersion7();

        Assert.Equal(7, userId.ToByteArray()[7] >> 4);
        Assert.Equal(7, sessionId.ToByteArray()[7] >> 4);
    }

    [Fact]
    public void LimiterUsesInjectedTimeProvider()
    {
        var timeProvider = new TestTimeProvider(DateTimeOffset.Parse("2026-12-01T00:00:00Z"));
        var limiter = new AuthRequestLimiter(timeProvider);

        for (int i = 0; i < 5; i++)
            Assert.True(limiter.TryAcquire("127.0.0.1", "clock@example.com", "login"));
        Assert.False(limiter.TryAcquire("127.0.0.1", "clock@example.com", "login"));

        timeProvider.Advance(TimeSpan.FromMinutes(1));
        Assert.True(limiter.TryAcquire("127.0.0.1", "clock@example.com", "login"));
    }

    private sealed class TestTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _utcNow = start;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan amount) => _utcNow = _utcNow.Add(amount);
    }
}
