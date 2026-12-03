namespace Api.Domain.Organization;

public sealed class TodoTag
{
    private TodoTag() { }

    public Guid TodoId { get; private set; }
    public Guid TagId { get; private set; }
    public Guid TaggedByUserId { get; private set; }
    public DateTimeOffset TaggedAt { get; private set; }

    public static TodoTag Create(Guid todoId, Guid tagId, Guid taggedByUserId, DateTimeOffset taggedAt)
    {
        if (todoId == Guid.Empty || tagId == Guid.Empty || taggedByUserId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");

        return new TodoTag
        {
            TodoId = todoId,
            TagId = tagId,
            TaggedByUserId = taggedByUserId,
            TaggedAt = taggedAt
        };
    }
}
