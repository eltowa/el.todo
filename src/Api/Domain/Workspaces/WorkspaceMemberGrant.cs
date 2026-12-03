

namespace Api.Domain.Workspaces;

/// <summary>
/// A per-member permission override. At most one row exists per
/// (workspace, member, permission); its <see cref="Effect"/> grants or denies
/// that permission on top of the member's role.
/// </summary>
public sealed class WorkspaceMemberGrant
{
    private WorkspaceMemberGrant() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid MemberUserId { get; private set; }
    public WorkspacePermission Permission { get; private set; }
    public GrantEffect Effect { get; private set; }
    public Guid? GrantedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ErrorOr<WorkspaceMemberGrant> Create(
        Guid workspaceId,
        Guid memberUserId,
        WorkspacePermission permission,
        GrantEffect effect,
        Guid grantedByUserId,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || memberUserId == Guid.Empty)
        {
            return
                Error.Validation("validation_failed", "Workspace and member are required.");
        }

        if (!Enum.IsDefined(effect))
        {
            return
                Error.Validation("grant_effect_invalid", "Effect must be Grant or Deny.");
        }

        return new WorkspaceMemberGrant
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            MemberUserId = memberUserId,
            Permission = permission,
            Effect = effect,
            GrantedByUserId = grantedByUserId == Guid.Empty ? null : grantedByUserId,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool SetEffect(GrantEffect effect, Guid grantedByUserId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(effect))
        {
            throw new InvalidOperationException("grant_effect_invalid");
        }

        if (Effect == effect)
        {
            return false;
        }

        Effect = effect;
        GrantedByUserId = grantedByUserId == Guid.Empty ? null : grantedByUserId;
        UpdatedAt = now;
        return true;
    }
}
