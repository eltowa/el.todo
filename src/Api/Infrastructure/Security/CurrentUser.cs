using System.Security.Claims;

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

    private ClaimsPrincipal? Principal =>
        HttpUser?.Identity?.IsAuthenticated == true ? HttpUser : null;

    private ClaimsPrincipal? HttpUser => _httpContextAccessor.HttpContext?.User;

    private static Guid? ParseGuid(string? value) =>
        Guid.TryParse(value, out Guid parsed) ? parsed : null;
}
