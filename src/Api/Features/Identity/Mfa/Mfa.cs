using Api.Common.Http;

using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Identity.Mfa;

public static class MfaEndpoints
{
    private const string AuthenticatorProvider = "Authenticator";
    private const string Issuer = "el.todo";

    public static void MapMfa(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/me/mfa/setup", SetupAsync).RequireAuthorization();
        app.MapPost("/api/v1/me/mfa/enable", EnableAsync).RequireAuthorization();
        app.MapPost("/api/v1/me/mfa/recovery-codes", RegenerateRecoveryCodesAsync).RequireAuthorization();
        app.MapDelete("/api/v1/me/mfa", DisableAsync).RequireAuthorization();
    }

    private static async Task<IResult> SetupAsync(
        SetupRequest request,
        UserManager<TodoIdentityUser> users,
        AppDbContext db,
        ICurrentUser current,
        IAntiforgery antiforgery,
        HttpContext http)
    {
        IResult? csrf = await ValidateAntiforgeryAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Unauthenticated(http);

        TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return Unauthenticated(http);
        if (user.TwoFactorEnabled)
            return Problem(http, Error.Conflict("mfa_already_enabled", "MFA is already enabled."));
        if (!await users.CheckPasswordAsync(user, request.Password))
            return Problem(http, Error.Validation("invalid_password", "The password is invalid."));

        await users.ResetAuthenticatorKeyAsync(user);
        await RefreshCurrentSessionStampAsync(db, current, user, http.RequestAborted);
        string key = await users.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        string uri = BuildOtpAuthUri(user.Email ?? user.UserName ?? "user", key);
        await db.SaveChangesAsync(http.RequestAborted);
        return Results.Ok(new { sharedKey = key, otpauthUri = uri });
    }

    private static async Task<IResult> EnableAsync(
        CodeRequest request,
        UserManager<TodoIdentityUser> users,
        IAuditWriter audit,
        AppDbContext db,
        ICurrentUser current,
        IAntiforgery antiforgery,
        HttpContext http)
    {
        IResult? csrf = await ValidateAntiforgeryAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Unauthenticated(http);

        TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return Unauthenticated(http);

        bool valid = await users.VerifyTwoFactorTokenAsync(user, AuthenticatorProvider, request.Code);
        if (!valid)
            return Problem(http, Error.Validation("invalid_code", "The verification code is invalid."));

        await users.SetTwoFactorEnabledAsync(user, true);
        await RefreshCurrentSessionStampAsync(db, current, user, http.RequestAborted);
        IEnumerable<string>? codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        audit.Security(SecurityAuditType.MfaEnabled, userId, userId);
        await db.SaveChangesAsync();
        return Results.Ok(new { recoveryCodes = codes ?? [] });
    }

    private static async Task<IResult> RegenerateRecoveryCodesAsync(
        PasswordRequest request,
        UserManager<TodoIdentityUser> users,
        IAuditWriter audit,
        AppDbContext db,
        ICurrentUser current,
        IAntiforgery antiforgery,
        HttpContext http)
    {
        IResult? csrf = await ValidateAntiforgeryAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Unauthenticated(http);

        TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return Unauthenticated(http);
        if (!user.TwoFactorEnabled)
            return Problem(http, Error.Validation("mfa_not_enabled", "MFA is not enabled."));
        if (!await users.CheckPasswordAsync(user, request.Password))
            return Problem(http, Error.Validation("invalid_password", "The password is invalid."));

        IEnumerable<string>? codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        audit.Security(SecurityAuditType.RecoveryCodesRegenerated, userId, userId);
        await db.SaveChangesAsync();
        return Results.Ok(new { recoveryCodes = codes ?? [] });
    }

    private static async Task<IResult> DisableAsync(
        [Microsoft.AspNetCore.Mvc.FromBody] DisableRequest request,
        UserManager<TodoIdentityUser> users,
        ISessionService sessions,
        IAuditWriter audit,
        AppDbContext db,
        ICurrentUser current,
        IAntiforgery antiforgery,
        HttpContext http,
        TimeProvider timeProvider)
    {
        IResult? csrf = await ValidateAntiforgeryAsync(antiforgery, http);
        if (csrf is not null) return csrf;
        if (current.UserId is not Guid userId) return Unauthenticated(http);

        if (current.GlobalRoles.Contains("PlatformAdministrator", StringComparer.Ordinal))
            return Problem(http, Error.Forbidden("mfa_required_for_role", "This role requires MFA."));

        TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return Unauthenticated(http);
        if (!await users.CheckPasswordAsync(user, request.Password))
            return Problem(http, Error.Validation("invalid_password", "The password is invalid."));

        bool valid = await users.VerifyTwoFactorTokenAsync(user, AuthenticatorProvider, request.Code);
        if (!valid)
            return Problem(http, Error.Validation("invalid_code", "The verification code is invalid."));

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        await RefreshCurrentSessionStampAsync(db, current, user, http.RequestAborted);
        await sessions.RevokeAllAsync(userId, current.SessionId, "MfaDisabled", timeProvider.GetUtcNow(), http.RequestAborted);
        audit.Security(SecurityAuditType.MfaDisabled, userId, userId);
        await db.SaveChangesAsync(http.RequestAborted);
        return Results.NoContent();
    }

    private static async Task RefreshCurrentSessionStampAsync(
        AppDbContext db,
        ICurrentUser current,
        TodoIdentityUser user,
        CancellationToken cancellationToken)
    {
        if (current.SessionId is not Guid sessionId)
        {
            return;
        }

        UserSession? session = await db.UserSessions
            .FirstOrDefaultAsync(row => row.Id == sessionId && row.UserId == user.Id, cancellationToken);
        session?.UpdateSecurityStamp(user.SecurityStamp!);
    }

    private static string BuildOtpAuthUri(string account, string key)
    {
        string label = Uri.EscapeDataString($"{Issuer}:{account}");
        string issuer = Uri.EscapeDataString(Issuer);
        return $"otpauth://totp/{label}?secret={key}&issuer={issuer}&digits=6";
    }

    private static async Task<IResult?> ValidateAntiforgeryAsync(IAntiforgery antiforgery, HttpContext http)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(http);
            return null;
        }
        catch (AntiforgeryValidationException)
        {
            var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
            return Results.Json(error.ToProblemDetails(http), statusCode: 400);
        }
    }

    private static IResult Unauthenticated(HttpContext http)
    {
        var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
        return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
    }

    private static IResult Problem(HttpContext http, Error error)
    {
        return Results.Json(error.ToProblemDetails(http), statusCode: error.ToStatusCode());
    }

    public sealed record SetupRequest(string Password);
    public sealed record CodeRequest(string Code);
    public sealed record PasswordRequest(string Password);
    public sealed record DisableRequest(string Password, string Code);
}
