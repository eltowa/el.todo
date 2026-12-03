using System.Security.Claims;

using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;

using FluentValidation;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Identity.ChangePassword;

public static class ChangePassword
{
    public sealed record Request(string CurrentPassword, string NewPassword);
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.CurrentPassword).NotEmpty();
            RuleFor(x => x.NewPassword).NotEmpty();
        }
    }
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPut("/api/v1/me/password", async (
                Request request, Handler handler, HttpContext http,
                Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
            {
                try
                {
                    await antiforgery.ValidateRequestAsync(http);
                }
                catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status400BadRequest);
                }
                ErrorOr<bool> result = await handler.Handle(request, http.User);
                return !result.IsError
                    ? Results.NoContent()
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }
    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        AppDbContext db,
        IAuditWriter audit,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<bool>> Handle(Request request, ClaimsPrincipal principal)
        {
            string? id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(id, out Guid userId)) return (Error.Unauthorized("unauthenticated", "Authentication is required."));
            TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
            if (user is null) return (Error.Unauthorized("unauthenticated", "Authentication is required."));
            IdentityResult changed = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!changed.Succeeded)
                return (Error.Validation("invalid_current_password", "The current password is invalid."));
            string? sid = principal.FindFirstValue("sid");
            var sessions = await db.UserSessions.Where(x => x.UserId == userId && x.RevokedAt == null).ToListAsync();
            foreach (UserSession session in sessions)
            {
                if (Guid.TryParse(sid, out Guid currentSid) && session.Id == currentSid)
                {
                    session.UpdateSecurityStamp(user.SecurityStamp!);
                    continue;
                }
                session.Revoke("PasswordChanged", timeProvider.GetUtcNow());
            }
            audit.Security(SecurityAuditType.PasswordChanged, userId, userId);
            await db.SaveChangesAsync();
            return (true);
        }
    }
}
