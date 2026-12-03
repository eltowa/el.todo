using Api.Common.Http;
using Api.Infrastructure.Audit;
using Api.Infrastructure.Collaboration;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Security;
using Api.Services;
using Api.Services.Collaboration;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;

namespace Api.Configurations;

/// <summary>
/// Security setup: CSRF, authorization, rate limiting, the clock and the shared
/// access-control/audit services used by every slice.
/// </summary>
public static class SecurityConfigurationExtensions
{
    public static IHostApplicationBuilder AddApiSecurity(this IHostApplicationBuilder builder)
    {
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-XSRF-TOKEN";
        });
        builder.Services.AddAuthorization();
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
