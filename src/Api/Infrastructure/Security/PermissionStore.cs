using System.Security.Claims;

using Api.Domain.Identity;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;
using Api.Services.Identity;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Api.Infrastructure.Security;

/// <summary>
/// Permission assignments are Identity claims. Reads merge all role claims with
/// the user's direct claims; writes replace only claims of
/// <see cref="PermissionDefinition.ClaimType"/> and leave every other claim
/// untouched. PostgreSQL is the source of truth and Redis is a read-through
/// cache that is always treated as a miss on failure.
/// </summary>
public sealed class PermissionStore(
    AppDbContext db,
    RoleManager<IdentityRole<Guid>> roles,
    UserManager<TodoIdentityUser> users,
    IAuthorizationCache cache) : IPermissionStore
{
    public async Task<IReadOnlyList<PermissionDefinition>> GetDefinitionsAsync(CancellationToken ct)
    {
        IReadOnlyList<PermissionCatalogSnapshot>? cached = await cache.GetPermissionCatalogAsync(ct);
        if (cached is not null)
        {
            return cached
                .Select(item => PermissionDefinition.Create(
                    item.Name,
                    item.Category,
                    item.Description,
                    item.SortOrder))
                .ToArray();
        }

        PermissionDefinition[] definitions = await db.PermissionDefinitions
            .AsNoTracking()
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.Name)
            .ToArrayAsync(ct);

        IReadOnlyList<PermissionDefinition> result = definitions.Length == 0
            ? PermissionCatalog.Definitions
            : definitions;

        await cache.SetPermissionCatalogAsync(
            result
                .Select(item => new PermissionCatalogSnapshot(
                    item.Name,
                    item.Category,
                    item.Description,
                    item.SortOrder))
                .ToArray(),
            ct);

        return result;
    }

    public async Task<IReadOnlyList<string>> GetEffectivePermissionsAsync(
        Guid userId,
        CancellationToken ct)
    {
        IReadOnlyList<string>? cached = await cache.GetUserPermissionsAsync(userId, ct);
        if (cached is not null)
        {
            return cached;
        }

        Guid[] roleIds = await db.UserRoles
            .AsNoTracking()
            .Where(row => row.UserId == userId)
            .Select(row => row.RoleId)
            .ToArrayAsync(ct);

        string[] rolePermissions = roleIds.Length == 0
            ? []
            : await db.RoleClaims
                .AsNoTracking()
                .Where(claim => claim.ClaimType == PermissionDefinition.ClaimType
                    && roleIds.Contains(claim.RoleId))
                .Select(claim => claim.ClaimValue!)
                .ToArrayAsync(ct);

        string[] directPermissions = await db.UserClaims
            .AsNoTracking()
            .Where(claim => claim.UserId == userId
                && claim.ClaimType == PermissionDefinition.ClaimType)
            .Select(claim => claim.ClaimValue!)
            .ToArrayAsync(ct);

        IReadOnlySet<string> defined = await DefinedNamesAsync(ct);
        string[] permissions = rolePermissions
            .Concat(directPermissions)
            .Where(defined.Contains)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        await cache.SetUserPermissionsAsync(userId, permissions, ct);
        return permissions;
    }

    public async Task<IReadOnlyList<string>> GetRolePermissionsAsync(
        string roleName,
        CancellationToken ct)
    {
        IdentityRole<Guid>? role = await roles.FindByNameAsync(roleName);
        if (role is null)
        {
            return [];
        }

        return await db.RoleClaims
            .AsNoTracking()
            .Where(claim => claim.RoleId == role.Id
                && claim.ClaimType == PermissionDefinition.ClaimType)
            .Select(claim => claim.ClaimValue!)
            .OrderBy(name => name)
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<string>> GetDirectUserPermissionsAsync(
        Guid userId,
        CancellationToken ct) =>
        await db.UserClaims
            .AsNoTracking()
            .Where(claim => claim.UserId == userId
                && claim.ClaimType == PermissionDefinition.ClaimType)
            .Select(claim => claim.ClaimValue!)
            .OrderBy(name => name)
            .ToArrayAsync(ct);

    public async Task<ErrorOr<IReadOnlyList<string>>> ReplaceRolePermissionsAsync(
        string roleName,
        IReadOnlyCollection<string> permissions,
        CancellationToken ct)
    {
        IdentityRole<Guid>? role = await roles.FindByNameAsync(roleName);
        if (role is null)
        {
            return Error.NotFound("role_not_found", $"Role '{roleName}' does not exist.");
        }

        ErrorOr<string[]> validated = await ValidateAsync(permissions, ct);
        if (validated.IsError)
        {
            return validated.FirstError;
        }

        string[] desired = validated.Value;
        IList<Claim> existing = await roles.GetClaimsAsync(role);
        foreach (Claim claim in existing.Where(IsPermissionClaim).ToArray())
        {
            if (!desired.Contains(claim.Value, StringComparer.Ordinal))
            {
                IdentityResult removed = await roles.RemoveClaimAsync(role, claim);
                if (!removed.Succeeded)
                {
                    return IdentityError(removed);
                }
            }
        }

        HashSet<string> current = existing
            .Where(IsPermissionClaim)
            .Select(claim => claim.Value)
            .ToHashSet(StringComparer.Ordinal);
        foreach (string permission in desired.Where(name => !current.Contains(name)))
        {
            IdentityResult added = await roles.AddClaimAsync(
                role,
                new Claim(PermissionDefinition.ClaimType, permission));
            if (!added.Succeeded)
            {
                return IdentityError(added);
            }
        }

        Guid[] affectedUsers = await db.UserRoles
            .AsNoTracking()
            .Where(row => row.RoleId == role.Id)
            .Select(row => row.UserId)
            .ToArrayAsync(ct);
        foreach (Guid userId in affectedUsers)
        {
            await cache.InvalidateUserPermissionsAsync(userId, ct);
        }

        return desired;
    }

    public async Task<ErrorOr<IReadOnlyList<string>>> ReplaceUserPermissionsAsync(
        Guid userId,
        IReadOnlyCollection<string> permissions,
        CancellationToken ct)
    {
        TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return Error.NotFound("user_not_found", "The user does not exist.");
        }

        ErrorOr<string[]> validated = await ValidateAsync(permissions, ct);
        if (validated.IsError)
        {
            return validated.FirstError;
        }

        string[] desired = validated.Value;
        IList<Claim> existing = await users.GetClaimsAsync(user);
        foreach (Claim claim in existing.Where(IsPermissionClaim).ToArray())
        {
            if (!desired.Contains(claim.Value, StringComparer.Ordinal))
            {
                IdentityResult removed = await users.RemoveClaimAsync(user, claim);
                if (!removed.Succeeded)
                {
                    return IdentityError(removed);
                }
            }
        }

        HashSet<string> current = existing
            .Where(IsPermissionClaim)
            .Select(claim => claim.Value)
            .ToHashSet(StringComparer.Ordinal);
        foreach (string permission in desired.Where(name => !current.Contains(name)))
        {
            IdentityResult added = await users.AddClaimAsync(
                user,
                new Claim(PermissionDefinition.ClaimType, permission));
            if (!added.Succeeded)
            {
                return IdentityError(added);
            }
        }

        await cache.InvalidateUserPermissionsAsync(userId, ct);
        return desired;
    }

    private async Task<ErrorOr<string[]>> ValidateAsync(
        IReadOnlyCollection<string> permissions,
        CancellationToken ct)
    {
        string[] distinct = permissions
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        if (distinct.Length != permissions.Count)
        {
            return Error.Validation(
                "permission_duplicate",
                "Permission names must be non-empty and unique.");
        }

        IReadOnlySet<string> defined = await DefinedNamesAsync(ct);
        string? unknown = distinct.FirstOrDefault(name => !defined.Contains(name));
        return unknown is null
            ? distinct
            : Error.Validation(
                "permission_unknown",
                $"Permission '{unknown}' is not in the permission catalogue.");
    }

    private async Task<IReadOnlySet<string>> DefinedNamesAsync(CancellationToken ct)
    {
        IReadOnlyList<PermissionDefinition> definitions = await GetDefinitionsAsync(ct);
        return definitions
            .Select(item => item.Name)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static bool IsPermissionClaim(Claim claim) =>
        string.Equals(claim.Type, PermissionDefinition.ClaimType, StringComparison.Ordinal);

    private static Error IdentityError(IdentityResult result) =>
        Error.Failure(
            "permission_write_failed",
            string.Join("; ", result.Errors.Select(error => error.Description)));
}
