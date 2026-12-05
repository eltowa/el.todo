using System.Net;

namespace Api.Infrastructure.Identity;

public sealed class UserSession
{
    private UserSession() { }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public TodoIdentityUser User { get; private set; } = default!;
    public string SecurityStamp { get; private set; } = string.Empty;
    public string? RefreshTokenHash { get; private set; }
    public DateTimeOffset? RefreshTokenExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevokedReason { get; private set; }
    public IPAddress? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }
    public bool IsPersistent { get; private set; }

    public static UserSession Create(
        Guid id,
        Guid userId,
        string securityStamp,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        IPAddress? ipAddress,
        string? userAgent,
        bool isPersistent)
    {
        return new UserSession
        {
            Id = id,
            UserId = userId,
            SecurityStamp = securityStamp,
            CreatedAt = createdAt,
            LastSeenAt = createdAt,
            ExpiresAt = expiresAt,
            IpAddress = ipAddress,
            UserAgent = userAgent,
            IsPersistent = isPersistent
        };
    }

    public void UpdateSecurityStamp(string securityStamp) => SecurityStamp = securityStamp;

    public void SetRefreshToken(string refreshTokenHash, DateTimeOffset expiresAt)
    {
        RefreshTokenHash = refreshTokenHash;
        RefreshTokenExpiresAt = expiresAt;
    }

    public void MarkSeen(DateTimeOffset now) => LastSeenAt = now;

    public bool Revoke(string reason, DateTimeOffset now)
    {
        if (RevokedAt is not null) return false;
        RevokedAt = now;
        RevokedReason = reason;
        return true;
    }
}
