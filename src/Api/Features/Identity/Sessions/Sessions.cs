using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using FluentValidation;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Identity.Sessions;

public static class GetSessions
{
    public sealed record Item(
        Guid Id,
        string? IpAddress,
        string? UserAgent,
        bool IsPersistent,
        DateTimeOffset CreatedAt,
        DateTimeOffset LastSeenAt,
        DateTimeOffset ExpiresAt,
        bool IsCurrent);

    public sealed record Response(IReadOnlyList<Item> Items);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/me/sessions", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId)
                {
                    var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
                }

                List<Item> items = await db.UserSessions.AsNoTracking()
                    .Where(session => session.UserId == userId && session.RevokedAt == null)
                    .OrderByDescending(session => session.LastSeenAt)
                    .Select(session => new Item(
                        session.Id,
                        session.IpAddress == null ? null : session.IpAddress.ToString(),
                        session.UserAgent,
                        session.IsPersistent,
                        session.CreatedAt,
                        session.LastSeenAt,
                        session.ExpiresAt,
                        session.Id == current.SessionId))
                    .ToListAsync();

                return Results.Ok(new Response(items));
            }).RequireAuthorization();
        }
    }
}

public static class RevokeSession
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/me/sessions/{id:guid}", async (
                Guid id,
                ISessionService sessions,
                IAuditWriter audit,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider) =>
            {
                try { await antiforgery.ValidateRequestAsync(http); }
                catch (AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }

                if (current.UserId is not Guid userId)
                {
                    var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
                }

                bool revoked = await sessions.RevokeAsync(id, userId, "UserRevoked", timeProvider.GetUtcNow(), http.RequestAborted);
                if (!revoked)
                {
                    bool exists = await db.UserSessions.AsNoTracking().AnyAsync(session => session.Id == id && session.UserId == userId);
                    if (!exists)
                        return Results.NotFound();
                    return Results.NoContent();
                }

                audit.Security(SecurityAuditType.SessionRevoked, userId, userId);
                await db.SaveChangesAsync(http.RequestAborted);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public static class RevokeOtherSessions
{
    public sealed record Request(string Password);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Password).NotEmpty();
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/me/sessions", async (
                [Microsoft.AspNetCore.Mvc.FromBody] Request request,
                ISessionService sessions,
                Microsoft.AspNetCore.Identity.UserManager<TodoIdentityUser> users,
                IAuditWriter audit,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider) =>
            {
                try { await antiforgery.ValidateRequestAsync(http); }
                catch (AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }

                if (current.UserId is not Guid userId)
                {
                    var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
                }

                TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
                if (user is null || !await users.CheckPasswordAsync(user, request.Password))
                {
                    var error = Error.Validation("invalid_password", "The password is invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status400BadRequest);
                }

                int revoked = await sessions.RevokeAllAsync(userId, current.SessionId, "UserRevoked", timeProvider.GetUtcNow(), http.RequestAborted);
                if (revoked > 0)
                {
                    audit.Security(SecurityAuditType.AllSessionsRevoked, userId, userId);
                    await db.SaveChangesAsync(http.RequestAborted);
                }

                return Results.NoContent();
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }
}
