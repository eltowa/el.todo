namespace Api.Domain.Scheduling;

public enum ReminderStatus
{
    Scheduled,
    Processing,
    Sent,
    Cancelled,
    Skipped,
    Failed
}
