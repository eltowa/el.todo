using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

using Api.Domain.Identity;

using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Api.Infrastructure.Identity;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

public sealed record IssuedTokens(
    string AccessToken,
    DateTimeOffset AccessExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshExpiresAt);

/// <summary>
/// Creates short-lived access tokens and opaque, rotated refresh tokens. Refresh
/// tokens are stored only as hashes in <see cref="UserSession"/>.
/// </summary>
public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    private readonly JwtOptions _options = options.Value;

    public IssuedTokens Issue(
        TodoIdentityUser user,
        UserSession session,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        string authenticationMethod,
        bool persistent)
    {
        AccessToken access = CreateAccessToken(
            user,
            session,
            roles,
            permissions,
            authenticationMethod);
        DateTimeOffset now = timeProvider.GetUtcNow();
        string refreshToken = CreateRefreshToken();
        return new IssuedTokens(
            access.Value,
            access.ExpiresAt,
            refreshToken,
            RefreshExpiry(now, persistent));
    }

    public AccessToken CreateAccessToken(
        TodoIdentityUser user,
        UserSession session,
        IEnumerable<string> roles,
        IEnumerable<string> permissions,
        string authenticationMethod)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeOffset expires = now.AddMinutes(_options.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
            new("sid", session.Id.ToString()),
            new("tz", user.TimeZoneId),
            new("locale", user.Locale),
            new("amr", authenticationMethod)
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        claims.AddRange(permissions.Select(permission =>
            new Claim(PermissionDefinition.ClaimType, permission)));

        var credentials = new SigningCredentials(SigningKey(), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public DateTimeOffset RefreshExpiry(DateTimeOffset now, bool persistent) =>
        persistent
            ? now.AddDays(_options.RefreshTokenDays)
            : now.AddHours(_options.RefreshTokenHours);

    public static string CreateRefreshToken() =>
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));

    public static string HashRefreshToken(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));

    public SymmetricSecurityKey SigningKey() =>
        new(Encoding.UTF8.GetBytes(_options.SigningKey));

    public TokenValidationParameters ValidationParameters() =>
        new()
        {
            ValidateIssuer = true,
            ValidIssuer = _options.Issuer,
            ValidateAudience = true,
            ValidAudience = _options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = SigningKey(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.NameIdentifier,
            RoleClaimType = ClaimTypes.Role
        };
}
