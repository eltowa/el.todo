

namespace Api.Domain.Scheduling;

public sealed class Reminder
{
    private Reminder() { }

    public Guid Id { get; private set; }
    public Guid TodoId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public Guid RecipientUserId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public ReminderKind Kind { get; private set; }
    public DateTimeOffset? RemindAtInputUtc { get; private set; }
    public int? OffsetMinutes { get; private set; }
    public DateTimeOffset RemindAtUtc { get; private set; }
    public ReminderStatus Status { get; private set; }
    public string? ClaimedBy { get; private set; }
    public DateTimeOffset? ClaimedUntil { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }

    public static ErrorOr<Reminder> CreateAbsolute(
        Guid todoId,
        Guid? workspaceId,
        Guid recipientUserId,
        Guid createdByUserId,
        DateTimeOffset remindAtUtc,
        DateTimeOffset now)
    {
        if (!ValidCore(todoId, workspaceId, recipientUserId, createdByUserId))
            return Fail("Todo, recipient and creator are required.");
        if (remindAtUtc <= now)
            return
                Error.Validation("reminder_in_past", "Reminder time must be in the future.");

        return new Reminder
        {
            Id = Guid.CreateVersion7(),
            TodoId = todoId,
            WorkspaceId = workspaceId,
            RecipientUserId = recipientUserId,
            CreatedByUserId = createdByUserId,
            Kind = ReminderKind.Absolute,
            RemindAtInputUtc = remindAtUtc,
            RemindAtUtc = remindAtUtc,
            Status = ReminderStatus.Scheduled,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static ErrorOr<Reminder> CreateBeforeDue(
        Guid todoId,
        Guid? workspaceId,
        Guid recipientUserId,
        Guid createdByUserId,
        DateTimeOffset dueAt,
        int offsetMinutes,
        DateTimeOffset now)
    {
        if (!ValidCore(todoId, workspaceId, recipientUserId, createdByUserId))
            return Fail("Todo, recipient and creator are required.");
        if (offsetMinutes is < 1 or > 40320)
            return Fail("Offset must be between 1 and 40,320 minutes.");

        var remindAtUtc = dueAt.AddMinutes(-offsetMinutes);
        if (remindAtUtc <= now)
            return
                Error.Validation("reminder_in_past", "Computed reminder time must be in the future.");

        return new Reminder
        {
            Id = Guid.CreateVersion7(),
            TodoId = todoId,
            WorkspaceId = workspaceId,
            RecipientUserId = recipientUserId,
            CreatedByUserId = createdByUserId,
            Kind = ReminderKind.BeforeDue,
            OffsetMinutes = offsetMinutes,
            RemindAtUtc = remindAtUtc,
            Status = ReminderStatus.Scheduled,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void Claim(string worker, DateTimeOffset until)
    {
        Status = ReminderStatus.Processing;
        ClaimedBy = worker;
        ClaimedUntil = until;
    }

    public void Reschedule(DateTimeOffset remindAtUtc, DateTimeOffset now)
    {
        RemindAtUtc = remindAtUtc;
        if (Kind == ReminderKind.Absolute) RemindAtInputUtc = remindAtUtc;
        UpdatedAt = now;
    }

    public void SetOffset(int offsetMinutes) => OffsetMinutes = offsetMinutes;

    public bool Cancel(DateTimeOffset now)
    {
        if (Status == ReminderStatus.Cancelled) return false;
        if (Status is not (ReminderStatus.Scheduled or ReminderStatus.Processing))
            throw new InvalidOperationException("reminder_not_scheduled");
        Status = ReminderStatus.Cancelled;
        UpdatedAt = now;
        return true;
    }

    private static bool ValidCore(Guid todoId, Guid? workspaceId, Guid recipientUserId, Guid createdByUserId) =>
        todoId != Guid.Empty &&
        workspaceId != Guid.Empty &&
        recipientUserId != Guid.Empty &&
        createdByUserId != Guid.Empty;

    private static ErrorOr<Reminder> Fail(string detail) =>
        Error.Validation("invalid_reminder", detail);
}
