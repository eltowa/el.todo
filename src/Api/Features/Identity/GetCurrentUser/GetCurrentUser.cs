using Api.Common.Http;

using Api.Infrastructure.Identity;
using Api.Services;

using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.GetCurrentUser;

public static class GetCurrentUser
{
    public sealed record Response(
        Guid Id,
        string Email,
        string DisplayName,
        bool EmailConfirmed,
        string TimeZoneId,
        string Locale,
        bool MfaEnabled,
        bool HasPassword,
        string Status);
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/me", async (
                ICurrentUser current,
                UserManager<TodoIdentityUser> users,
                HttpContext http) =>
            {
                if (current.UserId is not Guid id)
                {
                    var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
                }
                TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
                if (user is null)
                {
                    var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
                }
                return Results.Ok(new Response(
                    user.Id,
                    user.Email ?? "",
                    user.DisplayName,
                    user.EmailConfirmed,
                    user.TimeZoneId,
                    user.Locale,
                    user.TwoFactorEnabled,
                    user.PasswordHash is not null,
                    user.Status));
            }).RequireAuthorization();
        }
    }
}
