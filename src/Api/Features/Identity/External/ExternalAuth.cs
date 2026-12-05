using System.Security.Claims;

using Api.Common.Http;

using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.External;

public static class ExternalAuthEndpoints
{
    private static readonly string[] KnownProviders = ["google", "microsoft", "test"];

    public static void MapExternalAuth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/auth/external/{provider}/challenge", ChallengeAsync).AllowAnonymous();
        app.MapGet("/api/v1/auth/external/{provider}/callback", CallbackAsync).AllowAnonymous();
        app.MapPost("/api/v1/me/external-logins/{provider}/link", LinkAsync).RequireAuthorization();
        app.MapDelete("/api/v1/me/external-logins/{provider}", UnlinkAsync).RequireAuthorization();
    }

    private static IResult ChallengeAsync(
        string provider,
        IEnumerable<IExternalAuthProvider> providers,
        IDataProtectionProvider dataProtection,
        HttpContext http)
    {
        if (!KnownProviders.Contains(provider, StringComparer.OrdinalIgnoreCase))
            return Problem(http, Error.Validation("provider_unknown", "The provider is not known."));

        IExternalAuthProvider? external = providers.FirstOrDefault(p => string.Equals(p.Name, provider, StringComparison.OrdinalIgnoreCase));
        if (external is null || !external.IsConfigured)
            return Problem(http, Error.Unexpected("provider_unavailable", "The provider is not available."));

        string redirectUri = $"{http.Request.Scheme}://{http.Request.Host}/api/v1/auth/external/{provider}/callback";
        string state = dataProtection.CreateProtector("external-auth-state").Protect(provider);
        return Results.Redirect(external.BuildChallengeUrl(state, redirectUri));
    }

    private static async Task<IResult> CallbackAsync(
        string provider,
        string? code,
        string? state,
        IEnumerable<IExternalAuthProvider> providers,
        IDataProtectionProvider dataProtection,
        UserManager<TodoIdentityUser> users,
        SignInManager<TodoIdentityUser> signIn,
        IWebHostEnvironment environment,
        JwtTokenService jwt,
        ISessionService sessions,
        IAuditWriter audit,
        AppDbContext db,
        IConfiguration configuration,
        HttpContext http,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        string? protectedState;
        try
        {
            protectedState = string.IsNullOrWhiteSpace(state)
                ? null
                : dataProtection.CreateProtector("external-auth-state").Unprotect(state);
        }
        catch (Exception)
        {
            protectedState = null;
        }

        if (protectedState is null || !string.Equals(protectedState, provider, StringComparison.OrdinalIgnoreCase))
            return Problem(http, Error.Validation("state_invalid", "The external login state is invalid."));

        IExternalAuthProvider? external = providers.FirstOrDefault(p => string.Equals(p.Name, provider, StringComparison.OrdinalIgnoreCase));
        if (external is null || !external.IsConfigured)
            return Problem(http, Error.Unexpected("provider_unavailable", "The provider is not available."));
        if (string.IsNullOrWhiteSpace(code))
            return Problem(http, Error.Unauthorized("external_login_failed", "The external assertion could not be validated."));

        ExternalIdentity? identity = await external.ExchangeAsync(code, cancellationToken);
        if (identity is null)
            return Problem(http, Error.Unauthorized("external_login_failed", "The external assertion could not be validated."));

        TodoIdentityUser? user = await users.FindByLoginAsync(identity.Provider, identity.ProviderKey);
        if (user is null && !string.IsNullOrWhiteSpace(identity.Email))
        {
            user = await users.FindByEmailAsync(identity.Email.Trim().ToLowerInvariant());
            if (user is not null)
                await users.AddLoginAsync(user, new UserLoginInfo(identity.Provider, identity.ProviderKey, identity.Provider));
        }

        if (user is null)
        {
            user = TodoIdentityUser.Create(identity.Email ?? "External user", timeProvider.GetUtcNow());
            user.Id = Guid.CreateVersion7();
            user.Email = identity.Email?.Trim().ToLowerInvariant();
            user.UserName = user.Email;
            user.EmailConfirmed = identity.EmailVerified;
            IdentityResult created = await users.CreateAsync(user);
            if (!created.Succeeded)
                return Problem(http, Error.Unauthorized("external_login_failed", "The account could not be created."));
            await users.AddLoginAsync(user, new UserLoginInfo(identity.Provider, identity.ProviderKey, identity.Provider));
        }

        if (user.Status != "Active")
            return Problem(http, Error.Unauthorized("external_login_failed", "The account is not active."));

        UserSession session = await sessions.CreateAsync(user.Id, user.SecurityStamp!, false, http, timeProvider.GetUtcNow(), cancellationToken);
        IList<string> roles = await users.GetRolesAsync(user);
        IssuedTokens tokens = jwt.Issue(user, session, roles, "external", persistent: false);
        session.SetRefreshToken(
            JwtTokenService.HashRefreshToken(tokens.RefreshToken),
            tokens.RefreshExpiresAt);
        audit.Security(SecurityAuditType.LoginSucceeded, user.Id, user.Id, new { provider });
        await db.SaveChangesAsync(cancellationToken);

        if (environment.IsEnvironment("Testing"))
        {
            var testClaims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new("sid", session.Id.ToString()),
                new("tz", user.TimeZoneId),
                new("locale", user.Locale),
                new("amr", "external")
            };
            testClaims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
            await signIn.SignInWithClaimsAsync(
                user,
                new AuthenticationProperties { IsPersistent = false, ExpiresUtc = session.ExpiresAt },
                testClaims);
        }

        string spaCallback = configuration["ExternalAuth:SpaCallbackUrl"] ?? "/auth/callback";
        string fragment = string.Join(
            '&',
            $"access_token={Uri.EscapeDataString(tokens.AccessToken)}",
            $"refresh_token={Uri.EscapeDataString(tokens.RefreshToken)}",
            $"expires_at={Uri.EscapeDataString(tokens.AccessExpiresAt.ToString("O"))}",
            "persistent=false",
            $"provider={Uri.EscapeDataString(provider)}");
        return Results.Redirect($"{spaCallback}#{fragment}");
    }

    private static async Task<IResult> LinkAsync(
        string provider,
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IAuditWriter audit,
        AppDbContext db,
        IAntiforgery antiforgery,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Results.Unauthorized();

        if (!KnownProviders.Contains(provider, StringComparer.OrdinalIgnoreCase))
            return Problem(http, Error.Validation("provider_unknown", "The provider is not known."));

        TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return Results.Unauthorized();

        // The link flow completes through the callback; here we reject a duplicate link.
        bool alreadyLinked = (await users.GetLoginsAsync(user)).Any(login => string.Equals(login.ProviderDisplayName, provider, StringComparison.OrdinalIgnoreCase));
        if (alreadyLinked)
            return Problem(http, Error.Conflict("external_already_linked", "The provider is already linked."));

        return Results.NoContent();
    }

    private static async Task<IResult> UnlinkAsync(
        string provider,
        UserManager<TodoIdentityUser> users,
        ICurrentUser current,
        IAuditWriter audit,
        AppDbContext db,
        IAntiforgery antiforgery,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Results.Unauthorized();

        TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return Results.Unauthorized();

        IList<UserLoginInfo> logins = await users.GetLoginsAsync(user);
        UserLoginInfo? login = logins.FirstOrDefault(item => string.Equals(item.ProviderDisplayName, provider, StringComparison.OrdinalIgnoreCase));
        if (login is null) return Results.NoContent();

        bool hasPassword = user.PasswordHash is not null;
        if (!hasPassword && logins.Count <= 1)
            return Problem(http, Error.Conflict("last_login_method", "This is the last usable login method."));

        await users.RemoveLoginAsync(user, login.ProviderDisplayName!, login.ProviderKey);
        audit.Security(SecurityAuditType.ExternalLoginUnlinked, userId, userId, new { provider });
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static IResult Problem(HttpContext http, Error error)
    {
        return Results.Json(error.ToProblemDetails(http), statusCode: error.ToStatusCode());
    }
}
