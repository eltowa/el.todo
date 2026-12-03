using Api.Infrastructure.Persistence;
using Api.Services.Identity;

using Microsoft.EntityFrameworkCore;

namespace Api.Infrastructure.Identity;

public sealed class SessionService(AppDbContext db) : ISessionService
{
    public Task<UserSession> CreateAsync(
        Guid userId,
        string securityStamp,
        bool persistent,
        HttpContext http,
        DateTimeOffset now,
        CancellationToken ct)
    {
        DateTimeOffset expires = now.Add(persistent ? TimeSpan.FromDays(14) : TimeSpan.FromHours(12));
        string userAgent = http.Request.Headers.UserAgent.ToString();
        var session = UserSession.Create(
            Guid.CreateVersion7(),
            userId,
            securityStamp,
            now,
            expires,
            http.Connection.RemoteIpAddress,
            userAgent[..Math.Min(400, userAgent.Length)],
            persistent);
        db.UserSessions.Add(session);
        return Task.FromResult(session);
    }

    public Task<bool> IsActiveAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken ct) =>
        db.UserSessions.AsNoTracking().AnyAsync(
            session => session.Id == sessionId
                && session.UserId == userId
                && session.RevokedAt == null
                && session.ExpiresAt > now,
            ct);

    public async Task<bool> RevokeAsync(
        Guid sessionId,
        Guid userId,
        string reason,
        DateTimeOffset now,
        CancellationToken ct)
    {
        UserSession? session = await db.UserSessions
            .FirstOrDefaultAsync(row => row.Id == sessionId && row.UserId == userId, ct);
        return session is not null && session.Revoke(reason, now);
    }

    public async Task<int> RevokeAllAsync(
        Guid userId,
        Guid? exceptSessionId,
        string reason,
        DateTimeOffset now,
        CancellationToken ct)
    {
        List<UserSession> sessions = await db.UserSessions
            .Where(session => session.UserId == userId
                && session.RevokedAt == null
                && (exceptSessionId == null || session.Id != exceptSessionId))
            .ToListAsync(ct);

        int revoked = 0;
        foreach (UserSession session in sessions)
        {
            if (session.Revoke(reason, now))
                revoked++;
        }

        return revoked;
    }
}
