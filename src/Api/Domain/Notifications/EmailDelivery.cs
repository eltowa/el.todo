namespace Api.Domain.Notifications;

public sealed class EmailDelivery
{
    private EmailDelivery() { }

    public Guid Id { get; private set; }
    public Guid? NotificationId { get; private set; }
    public Guid? RecipientUserId { get; private set; }
    public string ToAddress { get; private set; } = default!;
    public string TemplateKey { get; private set; } = default!;
    public string Locale { get; private set; } = "en";
    public string Subject { get; private set; } = default!;
    public byte[]? ProtectedPayload { get; private set; }
    public EmailDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public string? ClaimedBy { get; private set; }
    public DateTimeOffset? ClaimedUntil { get; private set; }
    public string? LastError { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public void Claim(string worker, DateTimeOffset until)
    {
        ClaimedBy = worker;
        ClaimedUntil = until;
    }

    public void MarkSent(string? providerMessageId, DateTimeOffset now)
    {
        Status = EmailDeliveryStatus.Sent;
        ProviderMessageId = providerMessageId;
        SentAt = now;
        CompletedAt = now;
        ProtectedPayload = null;
        ClaimedBy = null;
        ClaimedUntil = null;
        LastError = null;
    }

    public void ScheduleRetry(DateTimeOffset nextAttemptAt, string error, DateTimeOffset now)
    {
        AttemptCount++;
        Status = EmailDeliveryStatus.RetryScheduled;
        NextAttemptAt = nextAttemptAt;
        LastError = error;
        ClaimedBy = null;
        ClaimedUntil = null;
    }

    public void MarkFailed(string error, DateTimeOffset now)
    {
        AttemptCount++;
        Status = EmailDeliveryStatus.Failed;
        CompletedAt = now;
        ProtectedPayload = null;
        LastError = error;
        ClaimedBy = null;
        ClaimedUntil = null;
    }

    public static EmailDelivery Create(
        Guid? notificationId,
        Guid? recipientUserId,
        string toAddress,
        string templateKey,
        string locale,
        string subject,
        byte[]? protectedPayload,
        DateTimeOffset nextAttemptAt,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(toAddress) || string.IsNullOrWhiteSpace(templateKey) ||
            string.IsNullOrWhiteSpace(subject))
            throw new InvalidOperationException("validation_failed");

        return new EmailDelivery
        {
            Id = Guid.CreateVersion7(),
            NotificationId = notificationId,
            RecipientUserId = recipientUserId,
            ToAddress = toAddress.Trim(),
            TemplateKey = templateKey.Trim(),
            Locale = string.IsNullOrWhiteSpace(locale) ? "en" : locale.Trim(),
            Subject = subject.Trim(),
            ProtectedPayload = protectedPayload,
            Status = EmailDeliveryStatus.Queued,
            NextAttemptAt = nextAttemptAt,
            CreatedAt = now
        };
    }
}
