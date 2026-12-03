namespace Api.Domain.Scheduling;

public enum ScheduledOccurrenceStatus
{
    Generated,
    Failed,
    Skipped
}

public sealed class ScheduledOccurrence
{
    private ScheduledOccurrence() { }

    public Guid RecurrenceRuleId { get; private set; }
    public int OccurrenceNumber { get; private set; }
    public DateTimeOffset ScheduledForUtc { get; private set; }
    public Guid? GeneratedTodoId { get; private set; }
    public ScheduledOccurrenceStatus Status { get; private set; }
    public string? Error { get; private set; }
    public DateTimeOffset? GeneratedAt { get; private set; }

    public static ScheduledOccurrence Create(
        Guid recurrenceRuleId,
        int occurrenceNumber,
        DateTimeOffset scheduledForUtc,
        ScheduledOccurrenceStatus status)
    {
        if (recurrenceRuleId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");
        if (occurrenceNumber < 0)
            throw new InvalidOperationException("validation_failed");
        if (!Enum.IsDefined(status))
            throw new InvalidOperationException("validation_failed");

        return new ScheduledOccurrence
        {
            RecurrenceRuleId = recurrenceRuleId,
            OccurrenceNumber = occurrenceNumber,
            ScheduledForUtc = scheduledForUtc,
            Status = status
        };
    }
}
