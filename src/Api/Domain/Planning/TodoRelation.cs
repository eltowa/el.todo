

namespace Api.Domain.Planning;

/// <summary>A typed link between two todos (blocks, blocked-by, relates-to, duplicates).</summary>
public sealed class TodoRelation
{
    private TodoRelation() { }

    public Guid Id { get; private set; }
    public Guid SourceTodoId { get; private set; }
    public Guid TargetTodoId { get; private set; }
    public TodoRelationType RelationType { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ErrorOr<TodoRelation> Create(
        Guid sourceTodoId,
        Guid targetTodoId,
        TodoRelationType relationType,
        Guid createdByUserId,
        DateTimeOffset now)
    {
        if (sourceTodoId == Guid.Empty || targetTodoId == Guid.Empty)
        {
            return Error.Validation("validation_failed", "Both todos are required.");
        }

        if (sourceTodoId == targetTodoId)
        {
            return Error.Validation("relation_self", "A todo cannot relate to itself.");
        }

        return new TodoRelation
        {
            Id = Guid.CreateVersion7(),
            SourceTodoId = sourceTodoId,
            TargetTodoId = targetTodoId,
            RelationType = relationType,
            CreatedByUserId = createdByUserId == Guid.Empty ? null : createdByUserId,
            CreatedAt = now
        };
    }
}
