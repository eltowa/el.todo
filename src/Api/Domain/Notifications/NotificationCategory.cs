namespace Api.Domain.Notifications;

public enum NotificationCategory
{
    TaskAssigned,
    TaskUnassigned,
    CommentAdded,
    Mention,
    ReminderDue,
    WorkspaceInvitation,
    MemberJoined,
    MemberRemoved,
    MemberRoleChanged,
    TaskCompleted,
    SecurityAlert,
    AccountNotice
}

public static class NotificationCategoryRules
{
    public static bool IsMandatory(NotificationCategory category) =>
        category is NotificationCategory.SecurityAlert or NotificationCategory.WorkspaceInvitation;
}
