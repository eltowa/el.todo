using Api.Common.Http;

using Api.Infrastructure.Identity;
using Api.Services;

using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.Profile;

public static class GetProfile
{
    public sealed record Response(
        Guid Id,
        string Email,
        string DisplayName,
        string? AvatarUrl,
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
            app.MapGet("/api/v1/me/profile", async (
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
                    user.Email ?? string.Empty,
                    user.DisplayName,
                    user.AvatarUrl,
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
