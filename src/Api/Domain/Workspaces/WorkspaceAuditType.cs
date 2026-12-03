namespace Api.Domain.Workspaces;

public enum WorkspaceAuditType
{
    WorkspaceCreated,
    WorkspaceUpdated,
    WorkspaceArchived,
    WorkspaceDeleted,
    OwnershipTransferred,
    MemberInvited,
    InvitationResent,
    InvitationCancelled,
    InvitationExpired,
    InvitationAccepted,
    InvitationRejected,
    MemberRoleChanged,
    MemberRemoved,
    MemberLeft,
    MemberGrantsChanged,
    RoleCreated,
    RoleUpdated,
    RoleDeleted,
    OrganizationChanged
}
