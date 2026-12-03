using Api.Common.Http;

using Api.Common.Time;
using Api.Common.Validation;
using Api.Infrastructure.Identity;
using Api.Services;

using FluentValidation;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.Profile;

public static class UpdateProfile
{
    public sealed class Request
    {
        public string? DisplayName { get; set; }
        public string? AvatarUrl { get; set; }
        public string? TimeZoneId { get; set; }
        public string? Locale { get; set; }
    }

    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.DisplayName!).NotEmpty().MaximumLength(100).When(x => x.DisplayName is not null);
            RuleFor(x => x.AvatarUrl!).MaximumLength(500).When(x => x.AvatarUrl is not null);
        }
    }

    public sealed record Response(
        Guid Id,
        string Email,
        string DisplayName,
        string? AvatarUrl,
        string TimeZoneId,
        string Locale);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/me/profile", async (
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

                ErrorOr<Response> result = await handler.Handle(request, cancellationToken);
                return !result.IsError
                    ? Results.Ok(result.Value)
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
        }
    }

    public sealed class Handler(
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IClockZoneResolver clockZones,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (current.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
            if (user is null)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            string displayName = request.DisplayName is null ? user.DisplayName : request.DisplayName.Trim();
            if (string.IsNullOrEmpty(displayName) || displayName.Length > 100)
                return (Error.Validation("validation_failed", "Display name must contain 1 to 100 characters."));

            string? avatarUrl = request.AvatarUrl is null ? user.AvatarUrl : (string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim());
            if (avatarUrl is not null && avatarUrl.Length > 500)
                return (Error.Validation("validation_failed", "Avatar URL cannot exceed 500 characters."));

            string timeZoneId = request.TimeZoneId is null ? user.TimeZoneId : request.TimeZoneId.Trim();
            if (!clockZones.IsValid(timeZoneId))
                return (Error.Validation("invalid_time_zone", "The time zone is not known."));

            string locale = request.Locale is null ? user.Locale : request.Locale.Trim();
            if (locale.Length is < 2 or > 10)
                return (Error.Validation("invalid_locale", "The locale is invalid."));

            user.UpdateProfile(displayName, avatarUrl, timeZoneId, locale, timeProvider.GetUtcNow());
            IdentityResult updated = await users.UpdateAsync(user);
            if (!updated.Succeeded)
                return (Error.Validation("validation_failed", "The profile update is invalid."));

            return (new Response(user.Id, user.Email ?? string.Empty, user.DisplayName, user.AvatarUrl, user.TimeZoneId, user.Locale));
        }
    }
}
