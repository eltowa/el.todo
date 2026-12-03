namespace Api.Domain.Notifications;

public enum EmailDeliveryStatus
{
    Queued,
    Sending,
    RetryScheduled,
    Sent,
    Failed,
    Suppressed
}
