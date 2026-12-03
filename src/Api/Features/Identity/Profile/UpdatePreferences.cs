using Api.Common.Http;

using Api.Common.Time;
using Api.Infrastructure.Identity;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.Profile;

public static class UpdatePreferences
{
    public sealed class Request
    {
        public string? TimeZoneId { get; set; }
        public string? Locale { get; set; }
    }

    public sealed record Response(string TimeZoneId, string Locale);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/me/preferences", async (
                Request request,
                Handler handler,
                IAntiforgery antiforgery,
                HttpContext http) =>
            {
                try { await antiforgery.ValidateRequestAsync(http); }
                catch (AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }

                ErrorOr<Response> result = await handler.Handle(request);
                return !result.IsError
                    ? Results.Ok(result.Value)
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).RequireAuthorization();
        }
    }

    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IClockZoneResolver clockZones,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request)
        {
            if (current.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
            if (user is null)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            string timeZoneId = request.TimeZoneId is null ? user.TimeZoneId : request.TimeZoneId.Trim();
            if (!clockZones.IsValid(timeZoneId))
                return (Error.Validation("invalid_time_zone", "The time zone is not known."));

            string locale = request.Locale is null ? user.Locale : request.Locale.Trim();
            if (locale.Length is < 2 or > 10)
                return (Error.Validation("invalid_locale", "The locale is invalid."));

            user.UpdateProfile(user.DisplayName, user.AvatarUrl, timeZoneId, locale, timeProvider.GetUtcNow());
            IdentityResult updated = await users.UpdateAsync(user);
            if (!updated.Succeeded)
                return (Error.Validation("validation_failed", "The preferences update is invalid."));

            return (new Response(user.TimeZoneId, user.Locale));
        }
    }
}
