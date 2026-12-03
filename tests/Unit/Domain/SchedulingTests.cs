using Api.Domain.Scheduling;

using Xunit;

namespace Api.Unit.Domain;

public sealed class SchedulingTests
{
    private static readonly Guid OwnerId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a11");
    private static readonly Guid TodoId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a12");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTime StartLocal = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Unspecified);

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public void RecurrenceRejectsIntervalOutsideOneToThreeSixtyFive(int interval)
    {
        var result = ValidRecurrence(interval: interval);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_recurrence", result.FirstError.Code);
    }

    [Fact]
    public void WeeklyRecurrenceRequiresWeekdays()
    {
        var result = ValidRecurrence(frequency: RecurrenceFrequency.Weekly, byWeekdays: null);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_recurrence", result.FirstError.Code);
    }

    [Fact]
    public void RecurrenceRejectsInvalidWeekday()
    {
        var result = ValidRecurrence(frequency: RecurrenceFrequency.Weekly, byWeekdays: [0, 8]);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_recurrence", result.FirstError.Code);
    }

    [Fact]
    public void RecurrenceRejectsBothEndConditions()
    {
        var result = ValidRecurrence(endsOnLocal: new DateOnly(2026, 12, 31), maxOccurrences: 5);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_recurrence", result.FirstError.Code);
    }

    [Fact]
    public void RecurrenceRejectsMissingTimeZone()
    {
        var result = ValidRecurrence(timeZoneId: "  ");

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_time_zone", result.FirstError.Code);
    }

    [Fact]
    public void DailyRecurrenceStartsActiveAndCanPauseResumeAndEnd()
    {
        var result = ValidRecurrence();

        Assert.True(result.IsSuccess);
        var rule = result.Value;
        Assert.Equal(RecurrenceFrequency.Daily, rule.Frequency);
        Assert.Equal(1, rule.IntervalCount);
        Assert.Equal(RecurrenceRuleStatus.Active, rule.Status);
        Assert.NotEqual(Guid.Empty, rule.Id);

        Assert.True(rule.Pause(Now));
        Assert.Equal(RecurrenceRuleStatus.Paused, rule.Status);
        Assert.False(rule.Pause(Now.AddMinutes(1)));

        Assert.True(rule.Resume(Now.AddMinutes(2)));
        Assert.Equal(RecurrenceRuleStatus.Active, rule.Status);

        Assert.True(rule.End(Now.AddMinutes(3)));
        Assert.Equal(RecurrenceRuleStatus.Ended, rule.Status);
        Assert.False(rule.End(Now.AddMinutes(4)));
    }

    [Fact]
    public void AbsoluteReminderRejectsPastTime()
    {
        var result = Reminder.CreateAbsolute(TodoId, null, OwnerId, OwnerId, Now.AddSeconds(-1), Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("reminder_in_past", result.FirstError.Code);
    }

    [Fact]
    public void AbsoluteReminderStartsScheduled()
    {
        var result = Reminder.CreateAbsolute(TodoId, null, OwnerId, OwnerId, Now.AddHours(1), Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(ReminderKind.Absolute, result.Value.Kind);
        Assert.Equal(ReminderStatus.Scheduled, result.Value.Status);
        Assert.Equal(Now.AddHours(1), result.Value.RemindAtUtc);
        Assert.Null(result.Value.OffsetMinutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40321)]
    public void BeforeDueReminderRejectsOffsetOutsideOneToFortyThousandThreeHundredTwenty(int offset)
    {
        var result = Reminder.CreateBeforeDue(TodoId, null, OwnerId, OwnerId, Now.AddDays(1), offset, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_reminder", result.FirstError.Code);
    }

    [Fact]
    public void BeforeDueReminderComputesRemindAtAndRejectsPastComputedTime()
    {
        var valid = Reminder.CreateBeforeDue(TodoId, null, OwnerId, OwnerId, Now.AddDays(1), 60, Now);
        Assert.True(valid.IsSuccess);
        Assert.Equal(Now.AddDays(1).AddMinutes(-60), valid.Value.RemindAtUtc);
        Assert.Equal(60, valid.Value.OffsetMinutes);

        var past = Reminder.CreateBeforeDue(TodoId, null, OwnerId, OwnerId, Now.AddMinutes(30), 60, Now);
        Assert.False(past.IsSuccess);
        Assert.Equal("reminder_in_past", past.FirstError.Code);
    }

    [Fact]
    public void ReminderCancelIsIdempotent()
    {
        var reminder = Reminder.CreateAbsolute(TodoId, null, OwnerId, OwnerId, Now.AddHours(1), Now).Value;

        Assert.True(reminder.Cancel(Now));
        Assert.Equal(ReminderStatus.Cancelled, reminder.Status);
        Assert.False(reminder.Cancel(Now.AddMinutes(1)));
    }

    [Fact]
    public void ScheduledOccurrenceRequiresNonNegativeNumberAndValidStatus()
    {
        var ruleId = Guid.CreateVersion7();

        Assert.Throws<InvalidOperationException>(() =>
            ScheduledOccurrence.Create(ruleId, -1, Now, ScheduledOccurrenceStatus.Generated));
        Assert.Throws<InvalidOperationException>(() =>
            ScheduledOccurrence.Create(Guid.Empty, 0, Now, ScheduledOccurrenceStatus.Generated));
    }

    private static ErrorOr<RecurrenceRule> ValidRecurrence(
        RecurrenceFrequency frequency = RecurrenceFrequency.Daily,
        int interval = 1,
        short[]? byWeekdays = null,
        short? byMonthDay = null,
        string? timeZoneId = "UTC",
        DateOnly? endsOnLocal = null,
        int? maxOccurrences = null) =>
        RecurrenceRule.Create(
            TodoId,
            null,
            OwnerId,
            frequency,
            interval,
            byWeekdays,
            byMonthDay,
            StartLocal,
            timeZoneId,
            endsOnLocal,
            maxOccurrences,
            GenerationPolicy.OnSchedule,
            Now);
}
