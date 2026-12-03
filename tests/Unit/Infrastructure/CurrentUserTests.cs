using System.Security.Claims;

using Api.Infrastructure.Security;

using Microsoft.AspNetCore.Http;

using Xunit;

namespace Unit.Infrastructure;

public sealed class CurrentUserTests
{
    private static CurrentUser Build(params Claim[] claims)
    {
        var identity = new ClaimsIdentity(claims, authenticationType: "test");
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        return new CurrentUser(new HttpContextAccessor { HttpContext = context });
    }

    [Fact]
    public void Anonymous_user_has_safe_defaults()
    {
        var user = new CurrentUser(new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

        Assert.False(user.IsAuthenticated);
        Assert.Null(user.UserId);
        Assert.Null(user.SessionId);
        Assert.Null(user.Email);
        Assert.Equal("UTC", user.TimeZoneId);
        Assert.Equal("en", user.Locale);
        Assert.Empty(user.GlobalRoles);
        Assert.False(user.HasMfa);
    }

    [Fact]
    public void Missing_http_context_is_anonymous()
    {
        var user = new CurrentUser(new HttpContextAccessor());

        Assert.False(user.IsAuthenticated);
        Assert.Null(user.UserId);
        Assert.Empty(user.GlobalRoles);
    }

    [Fact]
    public void Reads_identity_claims()
    {
        var id = Guid.CreateVersion7();
        var session = Guid.CreateVersion7();
        var user = Build(
            new Claim(ClaimTypes.NameIdentifier, id.ToString()),
            new Claim("sid", session.ToString()),
            new Claim(ClaimTypes.Email, "person@example.com"),
            new Claim("tz", "Europe/London"),
            new Claim("locale", "fr"),
            new Claim(ClaimTypes.Role, "PlatformAdministrator"),
            new Claim(ClaimTypes.Role, "StandardUser"),
            new Claim("amr", "mfa"));

        Assert.True(user.IsAuthenticated);
        Assert.Equal(id, user.UserId);
        Assert.Equal(session, user.SessionId);
        Assert.Equal("person@example.com", user.Email);
        Assert.Equal("Europe/London", user.TimeZoneId);
        Assert.Equal("fr", user.Locale);
        Assert.Contains("PlatformAdministrator", user.GlobalRoles);
        Assert.Equal(2, user.GlobalRoles.Count);
        Assert.True(user.HasMfa);
    }

    [Fact]
    public void Invalid_guid_claims_and_blank_roles_are_ignored()
    {
        var user = Build(
            new Claim(ClaimTypes.NameIdentifier, "not-a-guid"),
            new Claim("sid", "also-not-a-guid"),
            new Claim(ClaimTypes.Role, "  "),
            new Claim("amr", "pwd"));

        Assert.Null(user.UserId);
        Assert.Null(user.SessionId);
        Assert.Empty(user.GlobalRoles);
        Assert.False(user.HasMfa);
    }

    [Fact]
    public void Falls_back_to_plain_email_claim_and_identity_name()
    {
        var user = Build(new Claim("email", "alt@example.com"));
        Assert.Equal("alt@example.com", user.Email);
    }
}
