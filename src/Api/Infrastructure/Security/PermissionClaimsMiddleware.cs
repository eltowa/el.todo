using System.Security.Claims;

using Api.Services.Identity;

namespace Api.Infrastructure.Security;

/// <summary>
/// Resolves the authenticated user's effective permission claims once per
/// request. Reading through the store means a revoked role or user claim takes
/// effect on the next request instead of waiting for the access token to expire.
/// </summary>
public sealed class PermissionClaimsMiddleware(RequestDelegate next)
{
    public const string ItemKey = "permissions";

    public async Task InvokeAsync(HttpContext context, IPermissionStore permissions)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId))
        {
            context.Items[ItemKey] = await permissions.GetEffectivePermissionsAsync(
                userId,
                context.RequestAborted);
        }

        await next(context);
    }
}
