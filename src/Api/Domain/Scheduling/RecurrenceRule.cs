

namespace Api.Domain.Scheduling;

public enum RecurrenceRuleStatus
{
    Active,
    Paused,
    Ended
}

public sealed class RecurrenceRule
{
    private RecurrenceRule() { }

    public Guid Id { get; private set; }
    public Guid TemplateTodoId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public RecurrenceFrequency Frequency { get; private set; }
    public int IntervalCount { get; private set; }
    public short[]? ByWeekdays { get; private set; }
    public short? ByMonthDay { get; private set; }
    public DateTime StartLocal { get; private set; }
    public string TimeZoneId { get; private set; } = "UTC";
    public DateOnly? EndsOnLocal { get; private set; }
    public int? MaxOccurrences { get; private set; }
    public GenerationPolicy GenerationPolicy { get; private set; }
    public RecurrenceRuleStatus Status { get; private set; }
    public int OccurrencesGenerated { get; private set; }
    public DateTimeOffset? NextOccurrenceUtc { get; private set; }
    public string? ClaimedBy { get; private set; }
    public DateTimeOffset? ClaimedUntil { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<RecurrenceRule> Create(
        Guid templateTodoId,
        Guid? workspaceId,
        Guid ownerUserId,
        RecurrenceFrequency frequency,
        int intervalCount,
        short[]? byWeekdays,
        short? byMonthDay,
        DateTime startLocal,
        string? timeZoneId,
        DateOnly? endsOnLocal,
        int? maxOccurrences,
        GenerationPolicy generationPolicy,
        DateTimeOffset now)
    {
        if (templateTodoId == Guid.Empty || ownerUserId == Guid.Empty || workspaceId == Guid.Empty)
            return Fail("A template todo and owner are required.");
        if (!Enum.IsDefined(frequency))
            return Fail("Frequency is not valid.");
        if (intervalCount is < 1 or > 365)
            return Fail("Interval must be between 1 and 365.");
        if (byMonthDay is not null && byMonthDay != -1 && byMonthDay is < 1 or > 31)
            return Fail("Month day must be between 1 and 31, or -1.");
        if (byWeekdays is not null &&
            (byWeekdays.Length is < 1 or > 7 || byWeekdays.Any(day => day is < 1 or > 7)))
            return Fail("Weekdays must contain between 1 and 7 ISO weekday numbers.");
        if (frequency == RecurrenceFrequency.Weekly && byWeekdays is null)
            return Fail("Weekly recurrence requires at least one weekday.");
        if (endsOnLocal is not null && maxOccurrences is not null)
            return Fail("Use either an end date or a maximum occurrence count, not both.");
        if (maxOccurrences is <= 0)
            return Fail("Maximum occurrences must be positive.");
        if (!Enum.IsDefined(generationPolicy))
            return Fail("Generation policy is not valid.");
        if (string.IsNullOrWhiteSpace(timeZoneId))
            return
                Error.Validation("invalid_time_zone", "A time zone is required.");

        return new RecurrenceRule
        {
            Id = Guid.CreateVersion7(),
            TemplateTodoId = templateTodoId,
            WorkspaceId = workspaceId,
            OwnerUserId = ownerUserId,
            Frequency = frequency,
            IntervalCount = intervalCount,
            ByWeekdays = byWeekdays is null ? null : byWeekdays.Distinct().Order().ToArray(),
            ByMonthDay = byMonthDay,
            StartLocal = startLocal,
            TimeZoneId = timeZoneId.Trim(),
            EndsOnLocal = endsOnLocal,
            MaxOccurrences = maxOccurrences,
            GenerationPolicy = generationPolicy,
            Status = RecurrenceRuleStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void ScheduleNext(DateTimeOffset? nextOccurrenceUtc) => NextOccurrenceUtc = nextOccurrenceUtc;

    public void RecordGenerated(int occurrenceNumber, DateTimeOffset? nextOccurrenceUtc, DateTimeOffset now)
    {
        OccurrencesGenerated = Math.Max(OccurrencesGenerated, occurrenceNumber + 1);
        NextOccurrenceUtc = nextOccurrenceUtc;
        UpdatedAt = now;
    }

    public bool Pause(DateTimeOffset now)
    {
        if (Status == RecurrenceRuleStatus.Paused) return false;
        if (Status == RecurrenceRuleStatus.Ended) throw new InvalidOperationException("invalid_state_transition");
        Status = RecurrenceRuleStatus.Paused;
        NextOccurrenceUtc = null;
        UpdatedAt = now;
        return true;
    }

    public bool Resume(DateTimeOffset now)
    {
        if (Status == RecurrenceRuleStatus.Active) return false;
        if (Status == RecurrenceRuleStatus.Ended) throw new InvalidOperationException("invalid_state_transition");
        Status = RecurrenceRuleStatus.Active;
        UpdatedAt = now;
        return true;
    }

    public bool End(DateTimeOffset now)
    {
        if (Status == RecurrenceRuleStatus.Ended) return false;
        Status = RecurrenceRuleStatus.Ended;
        NextOccurrenceUtc = null;
        UpdatedAt = now;
        return true;
    }

    private static ErrorOr<RecurrenceRule> Fail(string detail) =>
        Error.Validation("invalid_recurrence", detail);
}
