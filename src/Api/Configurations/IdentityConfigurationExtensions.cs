using System.Security.Claims;

using Api.Common.Http;

using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services.Identity;

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Api.Configurations;

/// <summary>
/// Identity setup: ASP.NET Core Identity, the session-aware auth cookie, the
/// outbound identity email sender and the configured external providers.
/// </summary>
public static class IdentityConfigurationExtensions
{
    public static IHostApplicationBuilder AddApiIdentity(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<ISessionService, SessionService>();
        builder.Services.AddScoped<JwtTokenService>();
        builder.Services.AddOptions<JwtOptions>()
            .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.SigningKey) && options.SigningKey.Length >= 32,
                "Jwt:SigningKey must contain at least 32 characters.")
            .Validate(options => options.AccessTokenMinutes > 0, "Jwt:AccessTokenMinutes must be positive.")
            .ValidateOnStart();
        builder.Services.AddIdentityCore<TodoIdentityUser>(options =>
        {
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = false;
            options.Password.RequireLowercase = false;
            options.Password.RequireUppercase = false;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.User.RequireUniqueEmail = true;
        })
            .AddRoles<IdentityRole<Guid>>()
            .AddSignInManager()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        bool allowTestCookie = builder.Environment.IsEnvironment("Testing");
        var authentication = builder.Services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = allowTestCookie ? "TestAuth" : JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = true;
                options.SaveToken = false;
                options.MapInboundClaims = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = builder.Configuration[$"{JwtOptions.SectionName}:Issuer"] ?? "el.todo",
                    ValidateAudience = true,
                    ValidAudience = builder.Configuration[$"{JwtOptions.SectionName}:Audience"] ?? "el.todo",
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        System.Text.Encoding.UTF8.GetBytes(
                            builder.Configuration[$"{JwtOptions.SectionName}:SigningKey"]
                            ?? "development-only-signing-key-change-me-32")),
                    // Lifetime is validated in OnTokenValidated against the
                    // application TimeProvider so tests and the session store
                    // share one clock.
                    ValidateLifetime = false,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = ClaimTypes.NameIdentifier,
                    RoleClaimType = ClaimTypes.Role
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        string? sid = context.Principal?.FindFirstValue("sid");
                        string? subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                        if (!Guid.TryParse(sid, out Guid sessionId) || !Guid.TryParse(subject, out Guid userId))
                        {
                            context.Fail("invalid_token");
                            return;
                        }

                        AppDbContext db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                        TimeProvider timeProvider = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                        DateTimeOffset now = timeProvider.GetUtcNow();
                        if (!long.TryParse(context.Principal?.FindFirstValue("exp"), out long expiresUnix)
                            || DateTimeOffset.FromUnixTimeSeconds(expiresUnix) <= now)
                        {
                            context.Fail("token_expired");
                            return;
                        }

                        if (long.TryParse(context.Principal?.FindFirstValue("nbf"), out long notBeforeUnix)
                            && DateTimeOffset.FromUnixTimeSeconds(notBeforeUnix) > now.AddSeconds(30))
                        {
                            context.Fail("token_not_yet_valid");
                            return;
                        }

                        UserSession? session = await db.UserSessions
                            .AsNoTracking()
                            .FirstOrDefaultAsync(row => row.Id == sessionId && row.UserId == userId);
                        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
                        {
                            context.Fail("session_invalid");
                            return;
                        }

                        TodoIdentityUser? user = await db.Users
                            .AsNoTracking()
                            .FirstOrDefaultAsync(row => row.Id == userId);
                        if (user is null || user.Status != "Active"
                            || !string.Equals(session.SecurityStamp, user.SecurityStamp, StringComparison.Ordinal))
                        {
                            context.Fail("session_invalid");
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                        context.Response.ContentType = "application/problem+json";
                        await context.Response.WriteAsJsonAsync(error.ToProblemDetails(context.HttpContext));
                    }
                };
            });

        if (allowTestCookie)
        {
            // Integration tests predate bearer tokens and drive authentication
            // through the TestServer cookie container. Production never registers
            // this scheme; the Testing default still prefers JWT when a request
            // carries an Authorization header.
            authentication
                .AddPolicyScheme("TestAuth", "TestAuth", options =>
                {
                    options.ForwardDefaultSelector = context =>
                        context.Request.Headers.Authorization.Count > 0
                            ? JwtBearerDefaults.AuthenticationScheme
                            : IdentityConstants.ApplicationScheme;
                })
                .AddCookie(IdentityConstants.ApplicationScheme, options =>
                {
                    options.Cookie.Name = "__Host-todo.test-auth";
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                    options.Events.OnRedirectToLogin = async context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                        context.Response.ContentType = "application/problem+json";
                        await context.Response.WriteAsJsonAsync(error.ToProblemDetails(context.HttpContext));
                    };
                    options.Events.OnRedirectToAccessDenied = async context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        var error = Error.Forbidden("forbidden", "You do not have permission to perform this action.");
                        context.Response.ContentType = "application/problem+json";
                        await context.Response.WriteAsJsonAsync(error.ToProblemDetails(context.HttpContext));
                    };
                    options.Events.OnValidatePrincipal = async context =>
                    {
                        string? sid = context.Principal?.FindFirstValue("sid");
                        if (!Guid.TryParse(sid, out Guid sessionId))
                        {
                            context.RejectPrincipal();
                            return;
                        }

                        AppDbContext db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                        TimeProvider timeProvider = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                        DateTimeOffset now = timeProvider.GetUtcNow();
                        UserSession? session = await db.UserSessions.FindAsync(sessionId);
                        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
                        {
                            context.RejectPrincipal();
                            return;
                        }

                        string? currentSecurityStamp = await db.Users
                            .Where(user => user.Id == session.UserId)
                            .Select(user => user.SecurityStamp)
                            .SingleOrDefaultAsync();
                        if (!string.Equals(session.SecurityStamp, currentSecurityStamp, StringComparison.Ordinal))
                        {
                            context.RejectPrincipal();
                        }
                    };
                });
        }

        builder.AddIdentityEmailSender();
        builder.AddExternalAuthProviders();
        return builder;
    }

    private static IHostApplicationBuilder AddIdentityEmailSender(this IHostApplicationBuilder builder)
    {
        if (builder.Environment.IsEnvironment("E2E"))
        {
            string? capturePath = builder.Configuration["IdentityEmailCapture:Path"];
            if (string.IsNullOrWhiteSpace(capturePath))
            {
                throw new InvalidOperationException("E2E requires IdentityEmailCapture:Path.");
            }

            builder.Services.AddScoped<IIdentityEmailSender>(_ => new E2EFileIdentityEmailSender(capturePath));
        }
        else
        {
            builder.Services.AddScoped<IIdentityEmailSender, Api.Infrastructure.Notifications.FluentIdentityEmailSender>();
        }

        return builder;
    }

    private static IHostApplicationBuilder AddExternalAuthProviders(this IHostApplicationBuilder builder)
    {
        foreach (IConfigurationSection providerSection in builder.Configuration.GetSection("ExternalAuth:Providers").GetChildren())
        {
            string providerName = providerSection.Key;
            var providerOptions = providerSection.Get<ExternalAuthProviderOptions>() ?? new();
            builder.Services.AddSingleton<IExternalAuthProvider>(services =>
                new ConfigurationExternalAuthProvider(
                    providerName,
                    providerOptions,
                    services.GetRequiredService<IHttpClientFactory>().CreateClient(providerName)));
        }

        return builder;
    }
}
