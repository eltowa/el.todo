using System.Text.Json;

using Microsoft.Extensions.Caching.Distributed;

namespace Api.Infrastructure.Security;

/// <summary>
/// Serializable view of the effective workspace membership kept in the
/// authorization cache. The database remains the source of truth; this type is
/// only the wire shape used between PostgreSQL and Redis.
/// </summary>
public sealed record MembershipSnapshot(
    string Role,
    bool IsActive,
    string WorkspaceStatus,
    Guid? CustomRoleId,
    string[] CustomRolePermissions,
    Dictionary<string, string> Grants);

public sealed record PermissionCatalogSnapshot(
    string Name,
    string Category,
    string Description,
    int SortOrder);

public interface IAuthorizationCache
{
    Task<MembershipSnapshot?> GetMembershipAsync(Guid userId, Guid workspaceId, CancellationToken ct);
    Task SetMembershipAsync(Guid userId, Guid workspaceId, MembershipSnapshot membership, CancellationToken ct);
    Task InvalidateMembershipAsync(Guid userId, Guid workspaceId, CancellationToken ct);
    Task InvalidateWorkspaceAsync(Guid workspaceId, CancellationToken ct);

    Task<IReadOnlyList<string>?> GetGlobalRolesAsync(Guid userId, CancellationToken ct);
    Task SetGlobalRolesAsync(Guid userId, IReadOnlyList<string> roles, CancellationToken ct);
    Task InvalidateUserAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<PermissionCatalogSnapshot>?> GetPermissionCatalogAsync(CancellationToken ct);
    Task SetPermissionCatalogAsync(IReadOnlyList<PermissionCatalogSnapshot> catalog, CancellationToken ct);

    Task<IReadOnlyList<string>?> GetUserPermissionsAsync(Guid userId, CancellationToken ct);
    Task SetUserPermissionsAsync(Guid userId, IReadOnlyList<string> permissions, CancellationToken ct);
    Task InvalidateUserPermissionsAsync(Guid userId, CancellationToken ct);
}

/// <summary>
/// Redis-backed authorization cache. Any cache failure is a miss, never an
/// allow decision: the caller falls back to PostgreSQL. Workspace-wide
/// invalidation rotates a version marker so every per-user key becomes
/// unreachable without a key scan.
/// </summary>
public sealed class DistributedAuthorizationCache(
    IDistributedCache cache,
    ILogger<DistributedAuthorizationCache> logger) : IAuthorizationCache
{
    private static readonly TimeSpan MembershipTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RolesTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CatalogTtl = TimeSpan.FromHours(1);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<MembershipSnapshot?> GetMembershipAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken ct)
    {
        string? version = await VersionAsync(workspaceId, ct);
        if (version is null)
        {
            return null;
        }

        string? json = await ReadStringAsync(MembershipKey(userId, workspaceId, version), ct);
        return json is null
            ? null
            : Deserialize<MembershipSnapshot>(json);
    }

    public async Task SetMembershipAsync(
        Guid userId,
        Guid workspaceId,
        MembershipSnapshot membership,
        CancellationToken ct)
    {
        string? version = await VersionAsync(workspaceId, ct);
        if (version is null)
        {
            return;
        }

        await WriteStringAsync(
            MembershipKey(userId, workspaceId, version),
            JsonSerializer.Serialize(membership, JsonOptions),
            MembershipTtl,
            ct);
    }

    public async Task InvalidateMembershipAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken ct)
    {
        string? version = await VersionAsync(workspaceId, ct);
        if (version is null)
        {
            return;
        }

        await RemoveAsync(MembershipKey(userId, workspaceId, version), ct);
    }

    public Task InvalidateWorkspaceAsync(Guid workspaceId, CancellationToken ct) =>
        WriteStringAsync(
            WorkspaceVersionKey(workspaceId),
            Guid.NewGuid().ToString("N"),
            expiration: null,
            ct);

    public async Task<IReadOnlyList<string>?> GetGlobalRolesAsync(
        Guid userId,
        CancellationToken ct)
    {
        string? json = await ReadStringAsync(GlobalRolesKey(userId), ct);
        return json is null
            ? null
            : Deserialize<string[]>(json);
    }

    public Task SetGlobalRolesAsync(
        Guid userId,
        IReadOnlyList<string> roles,
        CancellationToken ct) =>
        WriteStringAsync(
            GlobalRolesKey(userId),
            JsonSerializer.Serialize(roles, JsonOptions),
            RolesTtl,
            ct);

    public Task InvalidateUserAsync(Guid userId, CancellationToken ct) =>
        Task.WhenAll(
            RemoveAsync(GlobalRolesKey(userId), ct),
            RemoveAsync(UserPermissionsKey(userId), ct));

    public async Task<IReadOnlyList<PermissionCatalogSnapshot>?> GetPermissionCatalogAsync(
        CancellationToken ct)
    {
        string? json = await ReadStringAsync(PermissionCatalogKey, ct);
        return json is null
            ? null
            : Deserialize<PermissionCatalogSnapshot[]>(json);
    }

    public Task SetPermissionCatalogAsync(
        IReadOnlyList<PermissionCatalogSnapshot> catalog,
        CancellationToken ct) =>
        WriteStringAsync(
            PermissionCatalogKey,
            JsonSerializer.Serialize(catalog, JsonOptions),
            CatalogTtl,
            ct);

    public async Task<IReadOnlyList<string>?> GetUserPermissionsAsync(
        Guid userId,
        CancellationToken ct)
    {
        string? json = await ReadStringAsync(UserPermissionsKey(userId), ct);
        return json is null
            ? null
            : Deserialize<string[]>(json);
    }

    public Task SetUserPermissionsAsync(
        Guid userId,
        IReadOnlyList<string> permissions,
        CancellationToken ct) =>
        WriteStringAsync(
            UserPermissionsKey(userId),
            JsonSerializer.Serialize(permissions, JsonOptions),
            RolesTtl,
            ct);

    public Task InvalidateUserPermissionsAsync(Guid userId, CancellationToken ct) =>
        RemoveAsync(UserPermissionsKey(userId), ct);

    private async Task<string?> VersionAsync(Guid workspaceId, CancellationToken ct)
    {
        string key = WorkspaceVersionKey(workspaceId);
        try
        {
            string? version = await cache.GetStringAsync(key, ct);
            if (version is not null)
            {
                return version;
            }

            version = Guid.NewGuid().ToString("N");
            await cache.SetStringAsync(key, version, token: ct);
            return version;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Authorization cache version lookup failed for workspace {WorkspaceId}; falling back to the database.",
                workspaceId);
            return null;
        }
    }

    private async Task<string?> ReadStringAsync(string key, CancellationToken ct)
    {
        try
        {
            return await cache.GetStringAsync(key, ct);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Authorization cache read failed for {Key}; falling back to the database.",
                key);
            return null;
        }
    }

    private async Task WriteStringAsync(
        string key,
        string value,
        TimeSpan? expiration,
        CancellationToken ct)
    {
        try
        {
            if (expiration is null)
            {
                await cache.SetStringAsync(key, value, ct);
            }
            else
            {
                await cache.SetStringAsync(
                    key,
                    value,
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = expiration },
                    ct);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Authorization cache write failed for {Key}; continuing with the database.",
                key);
        }
    }

    private async Task RemoveAsync(string key, CancellationToken ct)
    {
        try
        {
            await cache.RemoveAsync(key, ct);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Authorization cache invalidation failed for {Key}.",
                key);
        }
    }

    private static T? Deserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string MembershipKey(Guid userId, Guid workspaceId, string version) =>
        $"authz:v1:user:{userId}:ws:{workspaceId}:g:{version}";

    private static string WorkspaceVersionKey(Guid workspaceId) =>
        $"authz:v1:ws:{workspaceId}:gen";

    private static string GlobalRolesKey(Guid userId) =>
        $"authz:v1:user:{userId}:roles";

    private static string UserPermissionsKey(Guid userId) =>
        $"authz:v1:user:{userId}:permissions";

    private const string PermissionCatalogKey = "authz:v1:permissions";
}

/// <summary>Used by the Testing environment so direct database setup in tests
/// cannot be shadowed by a stale cache entry.</summary>
public sealed class NullAuthorizationCache : IAuthorizationCache
{
    public Task<MembershipSnapshot?> GetMembershipAsync(Guid userId, Guid workspaceId, CancellationToken ct) =>
        Task.FromResult<MembershipSnapshot?>(null);

    public Task SetMembershipAsync(Guid userId, Guid workspaceId, MembershipSnapshot membership, CancellationToken ct) =>
        Task.CompletedTask;

    public Task InvalidateMembershipAsync(Guid userId, Guid workspaceId, CancellationToken ct) =>
        Task.CompletedTask;

    public Task InvalidateWorkspaceAsync(Guid workspaceId, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<string>?> GetGlobalRolesAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>?>(null);

    public Task SetGlobalRolesAsync(Guid userId, IReadOnlyList<string> roles, CancellationToken ct) =>
        Task.CompletedTask;

    public Task InvalidateUserAsync(Guid userId, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<PermissionCatalogSnapshot>?> GetPermissionCatalogAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PermissionCatalogSnapshot>?>(null);

    public Task SetPermissionCatalogAsync(IReadOnlyList<PermissionCatalogSnapshot> catalog, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<IReadOnlyList<string>?> GetUserPermissionsAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>?>(null);

    public Task SetUserPermissionsAsync(Guid userId, IReadOnlyList<string> permissions, CancellationToken ct) =>
        Task.CompletedTask;

    public Task InvalidateUserPermissionsAsync(Guid userId, CancellationToken ct) =>
        Task.CompletedTask;
}
