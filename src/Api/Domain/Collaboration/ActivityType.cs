namespace Api.Domain.Collaboration;

public enum ActivityType
{
    TodoCreated,
    TodoUpdated,
    TodoCompleted,
    TodoReopened,
    TodoDeleted,
    TodoRestored,
    TodoArchived,
    TodoUnarchived,
    SubtaskAdded,
    SubtaskUpdated,
    SubtaskCompleted,
    SubtaskDeleted,
    SubtaskReordered,
    TodoAssigned,
    TodoUnassigned,
    CommentAdded,
    CommentEdited,
    CommentDeleted
}
