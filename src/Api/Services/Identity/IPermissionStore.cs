using Api.Domain.Identity;

namespace Api.Services.Identity;

/// <summary>
/// Reads and writes the global Identity permission catalogue. Permission
/// assignments are ordinary Identity role/user claims, so they work with the
/// existing <c>asp_net_role_claims</c> and <c>asp_net_user_claims</c> tables.
/// </summary>
public interface IPermissionStore
{
    Task<IReadOnlyList<PermissionDefinition>> GetDefinitionsAsync(CancellationToken ct);

    Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<string>> GetRolePermissionsAsync(string roleName, CancellationToken ct);

    Task<IReadOnlyList<string>> GetDirectUserPermissionsAsync(Guid userId, CancellationToken ct);

    Task<ErrorOr<IReadOnlyList<string>>> ReplaceRolePermissionsAsync(
        string roleName,
        IReadOnlyCollection<string> permissions,
        CancellationToken ct);

    Task<ErrorOr<IReadOnlyList<string>>> ReplaceUserPermissionsAsync(
        Guid userId,
        IReadOnlyCollection<string> permissions,
        CancellationToken ct);
}
