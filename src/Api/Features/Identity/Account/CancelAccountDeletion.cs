using Api.Common.Http;

using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.Account;

public static class CancelAccountDeletion
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/me/deletion/cancel", async (
                Microsoft.AspNetCore.Identity.UserManager<TodoIdentityUser> users,
                IAuditWriter audit,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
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
                if (user is null)
                {
                    var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
                }

                if (!user.CancelDeletion(timeProvider.GetUtcNow()))
                {
                    var error = Error.Conflict("not_pending_deletion", "The account is not pending deletion.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status409Conflict);
                }

                await users.UpdateAsync(user);
                audit.Security(SecurityAuditType.AccountReactivated, userId, userId);
                await db.SaveChangesAsync(cancellationToken);
                return Results.Ok();
            }).RequireAuthorization();
        }
    }
}
