

namespace Api.Domain.Workspaces;

public sealed class WorkspaceMember
{
    private WorkspaceMember() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid UserId { get; private set; }
    public WorkspaceRole Role { get; private set; }
    public Guid? CustomRoleId { get; private set; }
    public WorkspaceMemberStatus Status { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }
    public Guid? RemovedByUserId { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<WorkspaceMember> CreateOwner(Guid workspaceId, Guid userId, DateTimeOffset now) =>
        CreateInternal(workspaceId, userId, WorkspaceRole.Owner, now);

    public static ErrorOr<WorkspaceMember> Create(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset now)
    {
        if (role == WorkspaceRole.Owner)
            return
                Error.Validation("invalid_role", "Owner membership is created through ownership transfer.");

        return CreateInternal(workspaceId, userId, role, now);
    }

    public bool ChangeRole(WorkspaceRole role, DateTimeOffset now)
    {
        if (Status != WorkspaceMemberStatus.Active)
            throw new InvalidOperationException("invalid_state_transition");
        if (role == WorkspaceRole.Owner)
            throw new InvalidOperationException("invalid_role");
        if (Role == role) return false;
        Role = role;
        return true;
    }

    public bool AssignCustomRole(Guid? customRoleId, DateTimeOffset now)
    {
        if (Status != WorkspaceMemberStatus.Active)
            throw new InvalidOperationException("invalid_state_transition");
        if (customRoleId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");
        if (CustomRoleId == customRoleId) return false;
        CustomRoleId = customRoleId;
        return true;
    }

    public bool Remove(Guid removedByUserId, DateTimeOffset now)
    {
        if (Status == WorkspaceMemberStatus.Removed) return false;
        if (Status != WorkspaceMemberStatus.Active) throw new InvalidOperationException("invalid_state_transition");
        if (removedByUserId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        Status = WorkspaceMemberStatus.Removed;
        EndedAt = now;
        RemovedByUserId = removedByUserId;
        return true;
    }

    public bool Leave(DateTimeOffset now)
    {
        if (Status == WorkspaceMemberStatus.Left) return false;
        if (Status != WorkspaceMemberStatus.Active) throw new InvalidOperationException("invalid_state_transition");
        Status = WorkspaceMemberStatus.Left;
        EndedAt = now;
        RemovedByUserId = null;
        return true;
    }

    private static ErrorOr<WorkspaceMember> CreateInternal(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || userId == Guid.Empty)
            return
                Error.Validation("validation_failed", "Workspace and user are required.");

        return new WorkspaceMember
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            UserId = userId,
            Role = role,
            Status = WorkspaceMemberStatus.Active,
            JoinedAt = now
        };
    }
}
