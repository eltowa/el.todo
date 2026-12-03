using System.Security.Claims;

using Api.Common.Http;

using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.Logout;

public static class Logout
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/logout", async (
                HttpContext http,
                SignInManager<TodoIdentityUser> signIn,
                AppDbContext db,
                IAuditWriter audit,
                Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery,
                TimeProvider timeProvider) =>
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
                if (http.User.Identity?.IsAuthenticated == true)
                {
                    string? sid = http.User.FindFirstValue("sid");
                    if (Guid.TryParse(sid, out Guid sessionId))
                    {
                        UserSession? session = await db.UserSessions.FindAsync(sessionId);
                        if (session is not null && session.Revoke("Logout", timeProvider.GetUtcNow()))
                            audit.Security(SecurityAuditType.SessionRevoked, session.UserId, session.UserId);
                        await db.SaveChangesAsync();
                    }
                    await signIn.SignOutAsync();
                }
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
