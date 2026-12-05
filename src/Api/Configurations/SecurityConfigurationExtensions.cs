using Api.Common.Http;
using Api.Infrastructure.Audit;
using Api.Infrastructure.Collaboration;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Security;
using Api.Services;
using Api.Services.Collaboration;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Api.Configurations;

/// <summary>
/// Security setup: CSRF, authorization, rate limiting, the clock and the shared
/// access-control/audit services used by every slice.
/// </summary>
public static class SecurityConfigurationExtensions
{
    public static IHostApplicationBuilder AddApiSecurity(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<IAntiforgery, NoopAntiforgery>();
        builder.Services.AddAuthorization();
        builder.Services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(365);
            options.IncludeSubDomains = true;
            options.Preload = true;
        });

        // Do not advertise the server software and cap request resource usage
        // (A05:2021). Reverse-proxy deployments still terminate TLS at nginx.
        builder.Services.Configure<KestrelServerOptions>(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 10 * 1024 * 1024;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(30);
            options.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(2);
        });
        builder.Services.AddRateLimitPolicies(builder.Configuration);
        builder.Services.AddSingleton<AuthRequestLimiter>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddHttpClient();
        builder.Services.AddScoped<ICurrentUser, CurrentUser>();
        builder.Services.AddScoped<ITodoAccess, TodoAccess>();
        builder.Services.AddScoped<IWorkspaceAccess, WorkspaceAccess>();
        builder.Services.AddScoped<IGlobalRoleGuard, GlobalRoleGuard>();
        builder.Services.AddScoped<IActivityWriter, ActivityWriter>();
        builder.Services.AddScoped<IAuditWriter, AuditWriter>();
        return builder;
    }
}
