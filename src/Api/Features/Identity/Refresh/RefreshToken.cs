using Api.Common.Http;
using Api.Common.Validation;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;

using FluentValidation;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Identity.Refresh;

public static class RefreshSession
{
    public sealed record Request(string RefreshToken);

    public sealed record Response(
        string AccessToken,
        string RefreshToken,
        DateTimeOffset ExpiresAt,
        bool Persistent);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.RefreshToken).NotEmpty();
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/refresh", async (
                Request request,
                Handler handler,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                ErrorOr<Response> result = await handler.Handle(request, cancellationToken);
                return !result.IsError
                    ? Results.Ok(result.Value)
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        AppDbContext db,
        UserManager<TodoIdentityUser> users,
        JwtTokenService jwt,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            string hash = JwtTokenService.HashRefreshToken(request.RefreshToken);
            UserSession? session = await db.UserSessions
                .FirstOrDefaultAsync(row => row.RefreshTokenHash == hash, cancellationToken);
            DateTimeOffset now = timeProvider.GetUtcNow();
            if (session is null
                || session.RevokedAt is not null
                || session.ExpiresAt <= now
                || session.RefreshTokenExpiresAt is not DateTimeOffset refreshExpires
                || refreshExpires <= now)
            {
                return Error.Unauthorized("refresh_invalid", "The refresh token is invalid or expired.");
            }

            TodoIdentityUser? user = await users.FindByIdAsync(session.UserId.ToString());
            if (user is null
                || user.Status != "Active"
                || !string.Equals(session.SecurityStamp, user.SecurityStamp, StringComparison.Ordinal))
            {
                return Error.Unauthorized("refresh_invalid", "The refresh token is invalid or expired.");
            }

            IList<string> roles = await users.GetRolesAsync(user);
            IssuedTokens tokens = jwt.Issue(user, session, roles, "refresh", session.IsPersistent);
            session.SetRefreshToken(
                JwtTokenService.HashRefreshToken(tokens.RefreshToken),
                tokens.RefreshExpiresAt);
            session.MarkSeen(now);
            await db.SaveChangesAsync(cancellationToken);

            return new Response(
                tokens.AccessToken,
                tokens.RefreshToken,
                tokens.AccessExpiresAt,
                session.IsPersistent);
        }
    }
}
