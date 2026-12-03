using System.Net;

namespace Api.Domain.Identity;

public sealed class SecurityAuditEvent
{
    private SecurityAuditEvent() { }

    public Guid Id { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string EventType { get; private set; } = default!;
    public Guid? ActorUserId { get; private set; }
    public Guid? SubjectUserId { get; private set; }
    public IPAddress? IpAddress { get; private set; }
    public string? CorrelationId { get; private set; }
    public string Data { get; private set; } = "{}";

    public static SecurityAuditEvent Create(
        string eventType,
        DateTimeOffset occurredAt,
        Guid? actorUserId = null,
        Guid? subjectUserId = null,
        IPAddress? ipAddress = null,
        string? correlationId = null,
        string? data = null)
    {
        if (string.IsNullOrWhiteSpace(eventType))
            throw new InvalidOperationException("validation_failed");

        return new SecurityAuditEvent
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = occurredAt,
            EventType = eventType.Trim(),
            ActorUserId = actorUserId,
            SubjectUserId = subjectUserId,
            IpAddress = ipAddress,
            CorrelationId = correlationId,
            Data = string.IsNullOrWhiteSpace(data) ? "{}" : data
        };
    }
}
