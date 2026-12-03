using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using FluentValidation;

using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.RegisterUser;

public static class RegisterUser
{
    public sealed record Request(string Email, string Password, string DisplayName);
    public sealed record Response(Guid UserId);
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
            RuleFor(x => x.Password).NotEmpty();
            RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        }
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/register", async (
                Request request,
                Handler handler,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                ErrorOr<Response> result = await handler.Handle(request, http, cancellationToken);
                return !result.IsError
                    ? Results.Created($"/api/v1/me", result.Value)
                    : result.FirstError.Type is ErrorType.Conflict
                        ? Results.Json(result.Errors.ToProblemDetails(http), statusCode: 409)
                        : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).AllowAnonymous().DisableAntiforgery().WithName("RegisterUser").AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        IIdentityEmailSender emailSender,
        IAuditWriter audit,
        AppDbContext db,
        AuthRequestLimiter limiter,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request, HttpContext http, CancellationToken cancellationToken)
        {
            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (!limiter.TryAcquire(ip, request.Email, "register"))
            {
                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "register").ToString();
                return (Error.Custom(429, "rate_limited", "Too many requests."));
            }
            string email = request.Email.Trim().ToLowerInvariant();
            if (await users.FindByEmailAsync(email) is not null)
                return (Error.Conflict("email_already_registered", "The email address is already registered."));

            var user = TodoIdentityUser.Create(request.DisplayName.Trim(), timeProvider.GetUtcNow());
            user.Id = Guid.CreateVersion7();
            user.Email = email;
            user.UserName = email;
            user.EmailConfirmed = false;
            IdentityResult created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                // One validation error per field so the response lists every problem.
                return created.Errors
                    .GroupBy(error => error.Code)
                    .Select(group => Error.Validation(
                        group.Key,
                        string.Join("; ", group.Select(error => error.Description).Distinct())))
                    .ToList();
            }

            string token = await users.GenerateEmailConfirmationTokenAsync(user);
            audit.Security(SecurityAuditType.AccountRegistered, user.Id, user.Id);
            await db.SaveChangesAsync(cancellationToken);
            await emailSender.SendConfirmationAsync(email, token, cancellationToken);
            return (new Response(user.Id));
        }
    }
}
