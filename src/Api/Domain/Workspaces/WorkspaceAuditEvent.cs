using System.Net;

namespace Api.Domain.Workspaces;

public sealed class WorkspaceAuditEvent
{
    private WorkspaceAuditEvent() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string EventType { get; private set; } = default!;
    public Guid? ActorUserId { get; private set; }
    public Guid? SubjectUserId { get; private set; }
    public string? CorrelationId { get; private set; }
    public string Data { get; private set; } = "{}";

    public static WorkspaceAuditEvent Create(
        Guid workspaceId,
        string eventType,
        DateTimeOffset occurredAt,
        Guid? actorUserId = null,
        Guid? subjectUserId = null,
        string? correlationId = null,
        string? data = null)
    {
        if (workspaceId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");
        if (string.IsNullOrWhiteSpace(eventType))
            throw new InvalidOperationException("validation_failed");

        return new WorkspaceAuditEvent
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            OccurredAt = occurredAt,
            EventType = eventType.Trim(),
            ActorUserId = actorUserId,
            SubjectUserId = subjectUserId,
            CorrelationId = correlationId,
            Data = string.IsNullOrWhiteSpace(data) ? "{}" : data
        };
    }
}
