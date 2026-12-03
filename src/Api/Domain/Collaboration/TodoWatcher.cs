namespace Api.Domain.Collaboration;

public sealed class TodoWatcher
{
    private TodoWatcher() { }

    public Guid TodoId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static TodoWatcher Create(Guid todoId, Guid userId, DateTimeOffset createdAt)
    {
        if (todoId == Guid.Empty || userId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");

        return new TodoWatcher
        {
            TodoId = todoId,
            UserId = userId,
            CreatedAt = createdAt
        };
    }
}
