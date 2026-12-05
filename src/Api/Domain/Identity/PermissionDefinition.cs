namespace Api.Domain.Identity;

/// <summary>
/// Global permission catalogue entry. Permissions are claim strings assigned to
/// an Identity role or user through <c>asp_net_role_claims</c> /
/// <c>asp_net_user_claims</c>; this table owns the metadata for each claim.
/// </summary>
public sealed class PermissionDefinition
{
    /// <summary>Claim type used for permission assignments.</summary>
    public const string ClaimType = "permission";

    private PermissionDefinition() { }

    public string Name { get; private set; } = "";
    public string Category { get; private set; } = "";
    public string Description { get; private set; } = "";
    public int SortOrder { get; private set; }

    public static PermissionDefinition Create(
        string name,
        string category,
        string description,
        int sortOrder) =>
        new()
        {
            Name = name,
            Category = category,
            Description = description,
            SortOrder = sortOrder
        };
}

/// <summary>
/// Canonical permission claim strings. Kept as constants instead of an enum so
/// a permission can be added by inserting a catalogue row and assigning the
/// claim, without a code change to an enum.
/// </summary>
public static class PermissionNames
{
    // Platform administration.
    public const string PlatformUsersView = "platform.users.view";
    public const string PlatformUsersManage = "platform.users.manage";
    public const string PlatformRolesManage = "platform.roles.manage";
    public const string PlatformPermissionsView = "platform.permissions.view";
    public const string PlatformPermissionsManage = "platform.permissions.manage";
    public const string PlatformAuditView = "platform.audit.view";
    public const string PlatformEmailView = "platform.email.view";
    public const string PlatformWorkspaceAuditView = "platform.workspaces.audit.view";

    // Workspace permissions.
    public const string WorkspaceUpdate = "workspace.update";
    public const string WorkspaceArchive = "workspace.archive";
    public const string WorkspaceDelete = "workspace.delete";
    public const string WorkspaceTransfer = "workspace.transfer";
    public const string WorkspaceMembersView = "workspace.members.view";
    public const string WorkspaceMembersInvite = "workspace.members.invite";
    public const string WorkspaceMembersManage = "workspace.members.manage";
    public const string WorkspaceTodosView = "workspace.todos.view";
    public const string WorkspaceTodosCreate = "workspace.todos.create";
    public const string WorkspaceTodosUpdate = "workspace.todos.update";
    public const string WorkspaceTodosComplete = "workspace.todos.complete";
    public const string WorkspaceTodosDelete = "workspace.todos.delete";
    public const string WorkspaceTodosAssign = "workspace.todos.assign";
    public const string WorkspaceCommentsCreate = "workspace.comments.create";
    public const string WorkspaceCommentsModerate = "workspace.comments.moderate";
    public const string WorkspaceOrganizationManage = "workspace.organization.manage";
    public const string WorkspaceReportsView = "workspace.reports.view";
    public const string WorkspaceReportsMembers = "workspace.reports.members";
    public const string WorkspaceReportsExport = "workspace.reports.export";
}

/// <summary>
/// The one global catalogue seeded into PostgreSQL. Definitions are listed
/// explicitly rather than generated from an enum; the enum remains only as a
/// compile-time symbol for the existing workspace slice code.
/// </summary>
public static class PermissionCatalog
{
    public static IReadOnlyList<PermissionDefinition> Definitions { get; } =
    [
        Entry(PermissionNames.PlatformUsersView, "Platform", "View platform users.", 1),
        Entry(PermissionNames.PlatformUsersManage, "Platform", "Disable, reactivate or edit platform users.", 2),
        Entry(PermissionNames.PlatformRolesManage, "Platform", "Assign global Identity roles to users.", 3),
        Entry(PermissionNames.PlatformPermissionsView, "Platform", "View permission definitions and assignments.", 4),
        Entry(PermissionNames.PlatformPermissionsManage, "Platform", "Assign permissions to roles and users.", 5),
        Entry(PermissionNames.PlatformAuditView, "Platform", "View security audit events.", 6),
        Entry(PermissionNames.PlatformEmailView, "Platform", "View email delivery records.", 7),
        Entry(PermissionNames.PlatformWorkspaceAuditView, "Platform", "View workspace audit events.", 8),

        Entry(PermissionNames.WorkspaceUpdate, "Workspace", "Rename or edit a workspace.", 20),
        Entry(PermissionNames.WorkspaceArchive, "Workspace", "Archive or restore a workspace.", 21),
        Entry(PermissionNames.WorkspaceDelete, "Workspace", "Delete a workspace.", 22),
        Entry(PermissionNames.WorkspaceTransfer, "Workspace", "Transfer workspace ownership.", 23),
        Entry(PermissionNames.WorkspaceMembersView, "Members", "View workspace members.", 30),
        Entry(PermissionNames.WorkspaceMembersInvite, "Members", "Invite new workspace members.", 31),
        Entry(PermissionNames.WorkspaceMembersManage, "Members", "Change roles and remove members.", 32),
        Entry(PermissionNames.WorkspaceTodosView, "Todos", "View todos.", 40),
        Entry(PermissionNames.WorkspaceTodosCreate, "Todos", "Create todos.", 41),
        Entry(PermissionNames.WorkspaceTodosUpdate, "Todos", "Edit todos.", 42),
        Entry(PermissionNames.WorkspaceTodosComplete, "Todos", "Complete or reopen todos.", 43),
        Entry(PermissionNames.WorkspaceTodosDelete, "Todos", "Delete or restore todos.", 44),
        Entry(PermissionNames.WorkspaceTodosAssign, "Todos", "Assign todos to members.", 45),
        Entry(PermissionNames.WorkspaceCommentsCreate, "Comments", "Comment on todos.", 50),
        Entry(PermissionNames.WorkspaceCommentsModerate, "Comments", "Edit or delete other members' comments.", 51),
        Entry(PermissionNames.WorkspaceOrganizationManage, "Organization", "Manage categories and tags.", 60),
        Entry(PermissionNames.WorkspaceReportsView, "Reports", "View reports.", 70),
        Entry(PermissionNames.WorkspaceReportsMembers, "Reports", "View per-member report data.", 71),
        Entry(PermissionNames.WorkspaceReportsExport, "Reports", "Export reports.", 72)
    ];

    public static IReadOnlySet<string> Names { get; } =
        Definitions.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);

    public static bool IsDefined(string name) => Names.Contains(name);

    private static PermissionDefinition Entry(
        string name,
        string category,
        string description,
        int sortOrder) =>
        PermissionDefinition.Create(name, category, description, sortOrder);
}
