namespace Api.Domain.Collaboration;

public sealed class TodoActivity
{
    private TodoActivity() { }

    public Guid Id { get; private set; }
    public Guid TodoId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public ActivityType ActivityType { get; private set; }
    public string Data { get; private set; } = "{}";
    public DateTimeOffset OccurredAt { get; private set; }

    public static TodoActivity Create(
        Guid todoId,
        Guid? workspaceId,
        Guid? actorUserId,
        ActivityType activityType,
        string? data,
        DateTimeOffset occurredAt)
    {
        if (todoId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");

        return new TodoActivity
        {
            Id = Guid.CreateVersion7(),
            TodoId = todoId,
            WorkspaceId = workspaceId,
            ActorUserId = actorUserId,
            ActivityType = activityType,
            Data = string.IsNullOrWhiteSpace(data) ? "{}" : data,
            OccurredAt = occurredAt
        };
    }
}
