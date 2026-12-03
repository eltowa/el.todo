using Api.Domain.Workspaces;

namespace Api.Services.Workspaces;

public sealed record Membership(
    Guid WorkspaceId,
    Guid UserId,
    WorkspaceRole Role,
    bool IsActive,
    WorkspaceStatus WorkspaceStatus,
    Guid? CustomRoleId = null,
    IReadOnlyCollection<WorkspacePermission>? CustomRolePermissions = null,
    IReadOnlyDictionary<WorkspacePermission, GrantEffect>? Grants = null);

public interface IWorkspaceAccess
{
    Task<Membership?> GetMembershipAsync(Guid workspaceId, Guid userId, CancellationToken ct);
    bool Has(Membership membership, WorkspacePermission permission);
    IQueryable<Guid> ActiveWorkspaceIds(Guid userId);
}
