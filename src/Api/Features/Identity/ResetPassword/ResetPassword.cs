using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;

using FluentValidation;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Identity.ResetPassword;

public static class ResetPassword
{
    public sealed record Request(string Email, string Token, string NewPassword);
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
            RuleFor(x => x.Token).NotEmpty();
            RuleFor(x => x.NewPassword).NotEmpty();
        }
    }
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/reset-password", async (
                Request request, Handler handler, HttpContext http) =>
            {
                ErrorOr<bool> result = await handler.Handle(request, http);
                return !result.IsError
                    ? Results.NoContent()
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
        }
    }
    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        AppDbContext db,
        IAuditWriter audit,
        AuthRequestLimiter limiter,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<bool>> Handle(Request request, HttpContext http)
        {
            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            string email = request.Email.Trim().ToLowerInvariant();
            if (!limiter.TryAcquire(ip, email, "reset-password"))
            {
                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, email, "reset-password").ToString();
                return (Error.Custom(429, "rate_limited", "Too many requests."));
            }
            TodoIdentityUser? user = await users.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
            if (user is null) return (Error.Validation("token_invalid", "The reset token is invalid."));
            IdentityResult reset = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
            if (!reset.Succeeded)
                return (Error.Validation("token_invalid", "The reset token or password is invalid."));
            user.LockoutEnd = null;
            await users.ResetAccessFailedCountAsync(user);
            await users.UpdateAsync(user);
            limiter.ResetEmail(request.Email, "login");
            var sessions = await db.UserSessions.Where(x => x.UserId == user.Id && x.RevokedAt == null).ToListAsync();
            foreach (UserSession session in sessions) session.Revoke("PasswordReset", timeProvider.GetUtcNow());
            audit.Security(SecurityAuditType.PasswordResetCompleted, user.Id, user.Id);
            await db.SaveChangesAsync();
            return (true);
        }
    }
}
