using System.Security.Claims;

using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Identity;

using FluentValidation;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.Login;

public static class Login
{
    public sealed record Request(string Email, string Password, bool Persistent);
    public sealed record Response(
        string Status,
        string AccessToken,
        string RefreshToken,
        DateTimeOffset ExpiresAt,
        bool Persistent);
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
            RuleFor(x => x.Password).NotEmpty();
        }
    }
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/auth/login", async (Request request, Handler handler, HttpContext http) =>
            {
                ErrorOr<Response> result = await handler.Handle(request, http);
                return !result.IsError ? Results.Ok(result.Value)
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
        }
    }
    public sealed class Handler(
        SignInManager<TodoIdentityUser> signIn,
        UserManager<TodoIdentityUser> users,
        ISessionService sessions,
        IPermissionStore permissionStore,
        JwtTokenService jwt,
        AppDbContext db,
        IWebHostEnvironment environment,
        IAuditWriter audit,
        AuthRequestLimiter limiter,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request, HttpContext http)
        {
            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (!limiter.TryAcquire(ip, request.Email, "login"))
            {
                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "login").ToString();
                return Error.Custom(429, "rate_limited", "Too many requests.");
            }
            string email = request.Email.Trim().ToLowerInvariant();
            TodoIdentityUser? user = await users.FindByEmailAsync(email);
            if (user is null)
            {
                audit.Security(SecurityAuditType.LoginFailed, null, null);
                await db.SaveChangesAsync();
                return Error.Unauthorized("invalid_credentials", "The credentials are invalid.");
            }
            if (user.Status != "Active")
            {
                audit.Security(SecurityAuditType.LoginFailed, user.Id, user.Id);
                await db.SaveChangesAsync();
                return Error.Unauthorized("invalid_credentials", "The credentials are invalid.");
            }
            Microsoft.AspNetCore.Identity.SignInResult signInResult =
                await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
            if (signInResult.IsLockedOut)
            {
                audit.Security(SecurityAuditType.AccountLockedOut, user.Id, user.Id);
                await db.SaveChangesAsync();
                http.Response.Headers.RetryAfter = "900";
                return Error.Forbidden("account_locked", "The account is temporarily locked.");
            }
            if (!signInResult.Succeeded)
            {
                audit.Security(SecurityAuditType.LoginFailed, user.Id, user.Id);
                await db.SaveChangesAsync();
                return Error.Unauthorized("invalid_credentials", "The credentials are invalid.");
            }
            if (!user.EmailConfirmed)
                return Error.Forbidden("email_not_confirmed", "Email confirmation is required.");

            DateTimeOffset now = timeProvider.GetUtcNow();
            UserSession session = await sessions.CreateAsync(
                user.Id,
                user.SecurityStamp!,
                request.Persistent,
                http,
                now,
                http.RequestAborted);
            IList<string> roles = await users.GetRolesAsync(user);
            IssuedTokens tokens = jwt.Issue(user, session, roles, "pwd", request.Persistent);
            session.SetRefreshToken(
                JwtTokenService.HashRefreshToken(tokens.RefreshToken),
                tokens.RefreshExpiresAt);
            audit.Security(SecurityAuditType.LoginSucceeded, user.Id, user.Id);
            await db.SaveChangesAsync(http.RequestAborted);

            if (environment.IsEnvironment("Testing"))
            {
                var claims = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new("sid", session.Id.ToString()),
                    new("tz", user.TimeZoneId),
                    new("locale", user.Locale),
                    new("amr", "pwd")
                };
                claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
                await signIn.SignInWithClaimsAsync(
                    user,
                    new AuthenticationProperties
                    {
                        IsPersistent = request.Persistent,
                        ExpiresUtc = session.ExpiresAt
                    },
                    claims);
            }

            return new Response(
                "Authenticated",
                tokens.AccessToken,
                tokens.RefreshToken,
                tokens.AccessExpiresAt,
                request.Persistent);
        }
    }
}
