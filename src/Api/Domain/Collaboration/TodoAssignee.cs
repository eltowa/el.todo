namespace Api.Domain.Collaboration;

public sealed class TodoAssignee
{
    private TodoAssignee() { }

    public Guid Id { get; private set; }
    public Guid TodoId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid AssigneeUserId { get; private set; }
    public Guid AssignedByUserId { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }
    public DateTimeOffset? UnassignedAt { get; private set; }
    public Guid? UnassignedByUserId { get; private set; }

    public static TodoAssignee Create(
        Guid todoId,
        Guid workspaceId,
        Guid assigneeUserId,
        Guid assignedByUserId,
        DateTimeOffset assignedAt)
    {
        if (todoId == Guid.Empty || workspaceId == Guid.Empty ||
            assigneeUserId == Guid.Empty || assignedByUserId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");

        return new TodoAssignee
        {
            Id = Guid.CreateVersion7(),
            TodoId = todoId,
            WorkspaceId = workspaceId,
            AssigneeUserId = assigneeUserId,
            AssignedByUserId = assignedByUserId,
            AssignedAt = assignedAt
        };
    }

    public bool Unassign(Guid unassignedByUserId, DateTimeOffset now)
    {
        if (UnassignedAt is not null) return false;
        if (unassignedByUserId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        UnassignedAt = now;
        UnassignedByUserId = unassignedByUserId;
        return true;
    }
}
