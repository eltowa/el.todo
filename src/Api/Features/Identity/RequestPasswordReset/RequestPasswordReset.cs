using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using FluentValidation;

using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.RequestPasswordReset;

public static class RequestPasswordReset
{
    public sealed record Request(string Email);
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Email).NotEmpty().EmailAddress();
    }
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/forgot-password", async (
                Request request, Handler handler, HttpContext http) =>
            {
                ErrorOr<bool> result = await handler.Handle(request, http);
                return !result.IsError
                    ? Results.Accepted()
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
        }
    }
    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        IIdentityEmailSender emailSender,
        IAuditWriter audit,
        AppDbContext db,
        AuthRequestLimiter limiter)
    {
        public async Task<ErrorOr<bool>> Handle(Request request, HttpContext http)
        {
            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (!limiter.TryAcquire(ip, request.Email, "forgot-password"))
            {
                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "forgot-password").ToString();
                var error = Error.Custom(429, "rate_limited", "Too many requests.");
                return (error);
            }
            string email = request.Email.Trim().ToLowerInvariant();
            TodoIdentityUser? user = await users.FindByEmailAsync(email);
            if (user is not null)
            {
                string token = await users.GeneratePasswordResetTokenAsync(user);
                audit.Security(SecurityAuditType.PasswordResetRequested, user.Id, user.Id);
                await db.SaveChangesAsync();
                await emailSender.SendPasswordResetAsync(email, token);
            }
            return (true);
        }
    }
}
