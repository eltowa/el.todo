using Api.Domain.Workspaces;

namespace Api.Services.Workspaces;

/// <summary>
/// Resolves the effective permissions for a workspace member from three layers:
/// the built-in base role, an optional custom role, and per-member grants.
/// Pure and database-free so it can be unit-tested directly.
/// </summary>
public static class EffectivePermissions
{
    public static bool Resolve(
        WorkspaceRole baseRole,
        IReadOnlyCollection<WorkspacePermission> customRolePermissions,
        IReadOnlyDictionary<WorkspacePermission, GrantEffect> grants,
        WorkspacePermission permission)
    {
        // The owner always holds every permission; grants can never remove one.
        if (baseRole == WorkspaceRole.Owner)
        {
            return true;
        }

        bool allowed = RolePermissions.Has(baseRole, permission)
            || customRolePermissions.Contains(permission);

        if (grants.TryGetValue(permission, out GrantEffect effect))
        {
            allowed = effect == GrantEffect.Grant;
        }

        return allowed;
    }

    public static IReadOnlySet<WorkspacePermission> ResolveAll(
        WorkspaceRole baseRole,
        IReadOnlyCollection<WorkspacePermission> customRolePermissions,
        IReadOnlyDictionary<WorkspacePermission, GrantEffect> grants) =>
        Enum.GetValues<WorkspacePermission>()
            .Where(permission => Resolve(baseRole, customRolePermissions, grants, permission))
            .ToHashSet();
}
