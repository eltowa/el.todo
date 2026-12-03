using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using FluentValidation;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Identity.ChangeEmail;

public static class ConfirmEmailChange
{
    public sealed record Request(string NewEmail, string Token);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.NewEmail).NotEmpty().EmailAddress().MaximumLength(256);
            RuleFor(x => x.Token).NotEmpty();
        }
    }

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/me/email/confirm", async (
                Request request,
                Handler handler,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                try { await antiforgery.ValidateRequestAsync(http); }
                catch (AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }

                ErrorOr<bool> result = await handler.Handle(request, cancellationToken);
                return !result.IsError
                    ? Results.NoContent()
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        ISessionService sessions,
        IAuditWriter audit,
        AppDbContext db,
        ICurrentUser current,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<bool>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (current.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
            if (user is null)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            string newEmail = request.NewEmail.Trim().ToLowerInvariant();
            if (string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase) && user.EmailConfirmed)
                return (true);

            IdentityResult changed = await users.ChangeEmailAsync(user, newEmail, request.Token);
            if (!changed.Succeeded)
                return (Error.Validation("token_invalid", "The email change token is invalid."));

            user.EmailConfirmed = true;
            await users.UpdateAsync(user);

            // Identity rotates the security stamp on email change; keep the current session valid.
            if (current.SessionId is Guid currentSessionId)
            {
                UserSession? session = await db.UserSessions
                    .FirstOrDefaultAsync(row => row.Id == currentSessionId && row.UserId == user.Id, cancellationToken);
                session?.UpdateSecurityStamp(user.SecurityStamp!);
            }

            await sessions.RevokeAllAsync(user.Id, current.SessionId, "EmailChanged", timeProvider.GetUtcNow(), cancellationToken);
            audit.Security(SecurityAuditType.EmailChanged, user.Id, user.Id);
            await db.SaveChangesAsync(cancellationToken);
            return (true);
        }
    }
}
