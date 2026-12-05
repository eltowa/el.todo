using System.Security.Claims;

using Api.Domain.Identity;
using Api.Services;

namespace Api.Infrastructure.Security;

public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public bool IsAuthenticated => HttpUser?.Identity?.IsAuthenticated == true;

    public Guid? UserId => ParseGuid(Principal?.FindFirstValue(ClaimTypes.NameIdentifier));

    public Guid? SessionId => ParseGuid(Principal?.FindFirstValue("sid"));

    public string? Email =>
        Principal?.FindFirstValue(ClaimTypes.Email)
        ?? Principal?.FindFirstValue("email")
        ?? Principal?.Identity?.Name;

    public string TimeZoneId => Principal?.FindFirstValue("tz") ?? "UTC";

    public string Locale => Principal?.FindFirstValue("locale") ?? "en";

    public IReadOnlyList<string> GlobalRoles =>
        Principal?.FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToArray()
        ?? [];

    public bool HasMfa =>
        Principal?.FindAll("amr").Any(claim =>
            string.Equals(claim.Value, "mfa", StringComparison.OrdinalIgnoreCase)) == true;

    public IReadOnlyList<string> Permissions =>
        _httpContextAccessor.HttpContext?.Items[PermissionClaimsMiddleware.ItemKey] as IReadOnlyList<string>
        ?? Principal?.FindAll(PermissionDefinition.ClaimType)
            .Select(claim => claim.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray()
        ?? [];

    public bool HasPermission(string permission) =>
        Permissions.Contains(permission, StringComparer.Ordinal);

    private ClaimsPrincipal? Principal =>
        HttpUser?.Identity?.IsAuthenticated == true ? HttpUser : null;

    private ClaimsPrincipal? HttpUser => _httpContextAccessor.HttpContext?.User;

    private static Guid? ParseGuid(string? value) =>
        Guid.TryParse(value, out Guid parsed) ? parsed : null;
}
