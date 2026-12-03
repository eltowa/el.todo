using System.Security.Claims;

using Api.Common.Http;

using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services.Identity;

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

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

        builder.Services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
            options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
            options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
        })
            .AddCookie(IdentityConstants.ApplicationScheme, options =>
            {
                options.Cookie.Name = "__Host-todo.auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.SlidingExpiration = true;
                options.ExpireTimeSpan = TimeSpan.FromDays(14);
                options.LoginPath = null;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    var error = Error.Unauthorized("unauthenticated", "Authentication is required.");
                    var problem = error.ToProblemDetails(context.HttpContext);
                    context.Response.ContentType = "application/problem+json";
                    return context.Response.WriteAsJsonAsync(problem);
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
                    UserSession? session = await db.UserSessions.FindAsync(sessionId);
                    TimeProvider timeProvider = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                    DateTimeOffset now = timeProvider.GetUtcNow();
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
                        return;
                    }

                    session.MarkSeen(now);
                    await db.SaveChangesAsync();
                };
            });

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
