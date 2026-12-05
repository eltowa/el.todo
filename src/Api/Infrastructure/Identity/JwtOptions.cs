namespace Api.Infrastructure.Identity;

/// <summary>
/// Bearer-token settings. The signing key must be provided by configuration in
/// every deployed environment; the Development value exists only for local use.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "el.todo";
    public string Audience { get; set; } = "el.todo";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 14;
    public int RefreshTokenHours { get; set; } = 12;
}
