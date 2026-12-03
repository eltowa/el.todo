using Api.Infrastructure.Identity;

namespace Api.Services.Identity;

public interface ISessionService
{
    Task<UserSession> CreateAsync(
        Guid userId,
        string securityStamp,
        bool persistent,
        HttpContext http,
        DateTimeOffset now,
        CancellationToken ct);

    Task<bool> IsActiveAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken ct);

    Task<bool> RevokeAsync(Guid sessionId, Guid userId, string reason, DateTimeOffset now, CancellationToken ct);

    Task<int> RevokeAllAsync(Guid userId, Guid? exceptSessionId, string reason, DateTimeOffset now, CancellationToken ct);
}
