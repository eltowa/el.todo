using System.Threading.RateLimiting;

using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Api.Common.Http;

public static class RateLimitPolicies
{
    public const string LoginPerIp = "login-per-ip";
    public const string LoginPerEmail = "login-per-email";
    public const string RegisterPerIp = "register-per-ip";
    public const string ResendPerEmail = "resend-per-email";
    public const string ForgotPerEmail = "forgot-per-email";
    public const string InvitationsPerWorkspace = "invitations-per-workspace";
    public const string InvitationResendPerInvitation = "invitation-resend-per-invitation";
    public const string ExportPerUser = "export-per-user";
    public const string AdminSearchPerUser = "admin-search-per-user";

    public static IReadOnlyList<PolicyDefinition> All { get; } =
    [
        new(LoginPerIp, "RateLimits:LoginPerIpPerMinute", 10, TimeSpan.FromMinutes(1)),
        new(LoginPerEmail, "RateLimits:LoginPerEmailPerMinute", 5, TimeSpan.FromMinutes(1)),
        new(RegisterPerIp, "RateLimits:RegisterPerIpPerHour", 5, TimeSpan.FromHours(1)),
        new(ResendPerEmail, "RateLimits:ResendPerEmailPerHour", 3, TimeSpan.FromHours(1)),
        new(ForgotPerEmail, "RateLimits:ForgotPerEmailPerHour", 3, TimeSpan.FromHours(1)),
        new(InvitationsPerWorkspace, "RateLimits:InvitationsPerWorkspacePerHour", 20, TimeSpan.FromHours(1)),
        new(InvitationResendPerInvitation, "RateLimits:InvitationResendPerInvitationPerHour", 3, TimeSpan.FromHours(1)),
        new(ExportPerUser, "RateLimits:ExportPerUserPerHour", 10, TimeSpan.FromHours(1)),
        new(AdminSearchPerUser, "RateLimits:AdminSearchPerUserPerMinute", 60, TimeSpan.FromMinutes(1))
    ];

    public static IServiceCollection AddRateLimitPolicies(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(RateLimitPolicyRegistration)))
        {
            return services;
        }

        services.AddSingleton<RateLimitPolicyRegistration>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            foreach (PolicyDefinition policy in All)
            {
                int permitLimit = ReadLimit(configuration, policy);
                options.AddPolicy(policy.Name, httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        $"{policy.Name}:{httpContext.User.Identity?.Name ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous"}",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = permitLimit,
                            Window = policy.Window,
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));
            }
        });

        return services;
    }

    private static int ReadLimit(IConfiguration configuration, PolicyDefinition policy) =>
        int.TryParse(configuration[policy.ConfigurationKey], out int configured) && configured > 0
            ? configured
            : policy.DefaultLimit;

    public sealed record PolicyDefinition(
        string Name,
        string ConfigurationKey,
        int DefaultLimit,
        TimeSpan Window);

    private sealed class RateLimitPolicyRegistration;
}
