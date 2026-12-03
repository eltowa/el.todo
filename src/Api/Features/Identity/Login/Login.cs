using System.Security.Claims;

using Api.Common.Http;

using Api.Common.Validation;
using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services;

using FluentValidation;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Api.Features.Identity.Login;

public static class Login
{
    public sealed record Request(string Email, string Password, bool Persistent);
    public sealed record Response(string Status);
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
        AppDbContext db,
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
                return (Error.Custom(429, "rate_limited", "Too many requests."));
            }
            string email = request.Email.Trim().ToLowerInvariant();
            TodoIdentityUser? user = await users.FindByEmailAsync(email);
            if (user is null)
            {
                audit.Security(SecurityAuditType.LoginFailed, null, null);
                await db.SaveChangesAsync();
                return (Error.Unauthorized("invalid_credentials", "The credentials are invalid."));
            }
            if (user.Status != "Active")
            {
                audit.Security(SecurityAuditType.LoginFailed, user.Id, user.Id);
                await db.SaveChangesAsync();
                return (Error.Unauthorized("invalid_credentials", "The credentials are invalid."));
            }
            Microsoft.AspNetCore.Identity.SignInResult signInResult =
                await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
            if (signInResult.IsLockedOut)
            {
                audit.Security(SecurityAuditType.AccountLockedOut, user.Id, user.Id);
                await db.SaveChangesAsync();
                http.Response.Headers.RetryAfter = "900";
                return (Error.Forbidden("account_locked", "The account is temporarily locked."));
            }
            if (!signInResult.Succeeded)
            {
                audit.Security(SecurityAuditType.LoginFailed, user.Id, user.Id);
                await db.SaveChangesAsync();
                return (Error.Unauthorized("invalid_credentials", "The credentials are invalid."));
            }
            if (!user.EmailConfirmed)
                return (Error.Forbidden("email_not_confirmed", "Email confirmation is required."));

            Guid sessionId = Guid.CreateVersion7();
            DateTimeOffset now = timeProvider.GetUtcNow();
            DateTimeOffset expires = now.Add(request.Persistent ? TimeSpan.FromDays(14) : TimeSpan.FromHours(12));
            db.UserSessions.Add(UserSession.Create(sessionId, user.Id, user.SecurityStamp!, now, expires,
                http.Connection.RemoteIpAddress, http.Request.Headers.UserAgent.ToString()[..Math.Min(400, http.Request.Headers.UserAgent.ToString().Length)], request.Persistent));
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new("sid", sessionId.ToString()),
                new("tz", user.TimeZoneId),
                new("locale", user.Locale),
                new("amr", "pwd")
            };
            foreach (string role in await users.GetRolesAsync(user))
                claims.Add(new Claim(ClaimTypes.Role, role));
            audit.Security(SecurityAuditType.LoginSucceeded, user.Id, user.Id);
            await db.SaveChangesAsync();
            var authenticationProperties = new AuthenticationProperties
            {
                IsPersistent = request.Persistent,
                AllowRefresh = request.Persistent,
                ExpiresUtc = expires
            };
            await signIn.SignInWithClaimsAsync(user, authenticationProperties, claims);
            return (new Response("Authenticated"));
        }
    }
}
