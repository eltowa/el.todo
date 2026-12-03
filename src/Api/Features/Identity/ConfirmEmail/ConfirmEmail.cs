using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;

using FluentValidation;

using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.ConfirmEmail;

public static class ConfirmEmail
{
    public sealed record Request(Guid UserId, string Token);
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.UserId).NotEmpty();
            RuleFor(x => x.Token).NotEmpty();
        }
    }
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/confirm-email", async (
                Request request, Handler handler, HttpContext http) =>
            {
                ErrorOr<bool> result = await handler.Handle(request, http);
                return !result.IsError ? Results.NoContent()
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
        }
    }
    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        IAuditWriter audit,
        AppDbContext db,
        AuthRequestLimiter limiter)
    {
        public async Task<ErrorOr<bool>> Handle(Request request, HttpContext http)
        {
            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            TodoIdentityUser? user = await users.FindByIdAsync(request.UserId.ToString());
            string email = user?.Email ?? request.UserId.ToString();
            if (!limiter.TryAcquire(ip, email, "confirm-email"))
            {
                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, email, "confirm-email").ToString();
                return (Error.Custom(429, "rate_limited", "Too many requests."));
            }
            if (user is null) return (Error.Validation("token_invalid", "The confirmation token is invalid."));
            if (user.EmailConfirmed) return (true);
            IdentityResult result = await users.ConfirmEmailAsync(user, request.Token);
            if (!result.Succeeded)
                return (Error.Validation("token_invalid", "The confirmation token is invalid."));

            audit.Security(SecurityAuditType.EmailConfirmed, user.Id, user.Id);
            await db.SaveChangesAsync();
            return (true);
        }
    }
}
