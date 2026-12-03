using Api.Common.Http;

using Api.Common.Validation;
using Api.Infrastructure.Identity;
using Api.Services.Identity;

using FluentValidation;

using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.ResendEmailConfirmation;

public static class ResendEmailConfirmation
{
    public sealed record Request(string Email);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator() => RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/resend-confirmation", async (
                Request request,
                Handler handler,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                ErrorOr<bool> result = await handler.Handle(request, http, cancellationToken);
                return !result.IsError
                    ? Results.Accepted()
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        IIdentityEmailSender emailSender,
        AuthRequestLimiter limiter)
    {
        public async Task<ErrorOr<bool>> Handle(Request request, HttpContext http, CancellationToken cancellationToken)
        {
            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            string email = request.Email.Trim().ToLowerInvariant();
            if (!limiter.TryAcquire(ip, email, "resend-confirmation"))
            {
                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, email, "resend-confirmation").ToString();
                return (Error.Custom(429, "rate_limited", "Too many requests."));
            }

            TodoIdentityUser? user = await users.FindByEmailAsync(email);
            if (user is not null && !user.EmailConfirmed)
            {
                string token = await users.GenerateEmailConfirmationTokenAsync(user);
                await emailSender.SendConfirmationAsync(email, token, cancellationToken);
            }

            return (true);
        }
    }
}
