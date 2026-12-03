using Api.Services;

namespace Api.Infrastructure.Security;

public interface IGlobalRoleGuard
{
    bool IsPlatformAdmin(ICurrentUser user);
    bool IsSupportAdmin(ICurrentUser user);
    bool HasMfa(ICurrentUser user);
}

public sealed class GlobalRoleGuard : IGlobalRoleGuard
{
    public bool IsPlatformAdmin(ICurrentUser user) =>
        user.GlobalRoles.Contains("PlatformAdministrator", StringComparer.Ordinal);

    public bool IsSupportAdmin(ICurrentUser user) =>
        user.GlobalRoles.Contains("SupportAdministrator", StringComparer.Ordinal) || IsPlatformAdmin(user);

    public bool HasMfa(ICurrentUser user) => user.HasMfa;
}
