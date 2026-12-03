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

namespace Api.Features.Identity.Account;

public static class DeleteAccount
{
    public sealed record Request(string Password, string Confirmation);

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Password).NotEmpty();
            RuleFor(x => x.Confirmation).NotEmpty();
        }
    }

    public sealed record Response(DateTimeOffset PurgeAt);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/me", async (
                [Microsoft.AspNetCore.Mvc.FromBody] Request request,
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

                ErrorOr<Response> result = await handler.Handle(request, cancellationToken);
                return !result.IsError
                    ? Results.Accepted(value: result.Value)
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
        IConfiguration configuration,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (current.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
            if (user is null)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            if (!await users.CheckPasswordAsync(user, request.Password))
                return (Error.Validation("invalid_password", "The password is invalid."));

            if (!string.Equals(request.Confirmation.Trim(), user.Email, StringComparison.OrdinalIgnoreCase))
                return (Error.Validation("validation_failed", "The confirmation text does not match."));

            bool ownsWorkspaces = await db.Workspaces.AsNoTracking()
                .AnyAsync(workspace => workspace.OwnerUserId == userId && workspace.Status != Api.Domain.Workspaces.WorkspaceStatus.Deleted, cancellationToken);
            if (ownsWorkspaces)
                return (Error.Conflict("owns_workspaces", "Transfer or delete your workspaces before deleting your account."));

            DateTimeOffset now = timeProvider.GetUtcNow();
            user.RequestDeletion(now);
            await users.UpdateAsync(user);
            await sessions.RevokeAllAsync(userId, null, "AccountDeleted", now, cancellationToken);
            audit.Security(SecurityAuditType.AccountDeletionRequested, userId, userId);
            await db.SaveChangesAsync(cancellationToken);

            int graceDays = configuration.GetValue("Identity:DeletionGraceDays", 30);
            return (new Response(now.AddDays(graceDays)));
        }
    }
}
