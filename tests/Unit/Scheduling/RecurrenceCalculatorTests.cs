using Api.Common.Time;
using Api.Domain.Scheduling;
using Api.Infrastructure.Scheduling;

using Xunit;

namespace Unit.Scheduling;

public sealed class RecurrenceCalculatorTests
{
    private static readonly Guid TodoId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a31");
    private static readonly Guid OwnerId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a32");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly RecurrenceCalculator _calculator = new(new NodaTimeClockZoneResolver());

    [Fact]
    public void Daily_occurrence_keeps_local_wall_time_across_spring_dst()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 3, 7, 9, 0, 0, DateTimeKind.Unspecified),
            "America/New_York");

        Assert.Equal(
            new DateTimeOffset(2026, 3, 7, 14, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 3, 8, 13, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
    }

    [Fact]
    public void Daily_occurrence_in_spring_forward_gap_shifts_forward_by_the_gap()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 3, 8, 2, 30, 0, DateTimeKind.Unspecified),
            "America/New_York");

        Assert.Equal(
            new DateTimeOffset(2026, 3, 8, 7, 30, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 3, 9, 6, 30, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
    }

    [Fact]
    public void Daily_occurrence_in_fall_back_ambiguity_uses_the_earlier_instant()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 11, 1, 1, 30, 0, DateTimeKind.Unspecified),
            "America/New_York");

        Assert.Equal(
            new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 11, 2, 6, 30, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
    }

    [Fact]
    public void Weekly_uses_sorted_weekdays_and_skips_occurrences_before_start()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Weekly,
            new DateTime(2026, 1, 7, 9, 0, 0, DateTimeKind.Unspecified),
            "Europe/London",
            byWeekdays: [5, 1, 3]);

        Assert.Equal(
            new DateTimeOffset(2026, 1, 7, 9, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 1, 9, 9, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
        Assert.Equal(
            new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 2));
    }

    [Fact]
    public void Weekly_interval_steps_whole_calendar_weeks()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Weekly,
            new DateTime(2026, 1, 5, 9, 0, 0, DateTimeKind.Unspecified),
            "Europe/London",
            interval: 2,
            byWeekdays: [1, 3, 5]);

        Assert.Equal(
            new DateTimeOffset(2026, 1, 5, 9, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 1, 7, 9, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
        Assert.Equal(
            new DateTimeOffset(2026, 1, 9, 9, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 2));
        Assert.Equal(
            new DateTimeOffset(2026, 1, 19, 9, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 3));
    }

    [Fact]
    public void Monthly_clamps_to_the_last_day_of_short_months()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Monthly,
            new DateTime(2026, 1, 31, 10, 0, 0, DateTimeKind.Unspecified),
            "Asia/Ho_Chi_Minh");

        Assert.Equal(
            new DateTimeOffset(2026, 1, 31, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 2, 28, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
        Assert.Equal(
            new DateTimeOffset(2026, 3, 31, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 2));
        Assert.Equal(
            new DateTimeOffset(2026, 4, 30, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 3));
    }

    [Fact]
    public void Monthly_minus_one_means_the_last_day_of_every_month()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Monthly,
            new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Unspecified),
            "Asia/Ho_Chi_Minh",
            byMonthDay: -1);

        Assert.Equal(
            new DateTimeOffset(2026, 1, 31, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 2, 28, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
    }

    [Fact]
    public void Monthly_explicit_day_is_clamped_in_short_months()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Monthly,
            new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Unspecified),
            "Asia/Ho_Chi_Minh",
            byMonthDay: 31);

        Assert.Equal(
            new DateTimeOffset(2026, 1, 31, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 2, 28, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
        Assert.Equal(
            new DateTimeOffset(2026, 3, 31, 3, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 2));
    }

    [Fact]
    public void Yearly_february_29_becomes_february_28_in_non_leap_years()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Yearly,
            new DateTime(2024, 2, 29, 8, 0, 0, DateTimeKind.Unspecified),
            "Europe/London");

        Assert.Equal(
            new DateTimeOffset(2024, 2, 29, 8, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2025, 2, 28, 8, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
        Assert.Equal(
            new DateTimeOffset(2028, 2, 29, 8, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 4));
    }

    [Fact]
    public void Lord_Howe_gap_and_ambiguity_follow_lenient_resolution()
    {
        RecurrenceRule gap = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 10, 4, 2, 15, 0, DateTimeKind.Unspecified),
            "Australia/Lord_Howe");
        Assert.Equal(
            new DateTimeOffset(2026, 10, 3, 15, 45, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(gap, 0));

        RecurrenceRule ambiguity = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 4, 5, 1, 45, 0, DateTimeKind.Unspecified),
            "Australia/Lord_Howe");
        Assert.Equal(
            new DateTimeOffset(2026, 4, 4, 14, 45, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(ambiguity, 0));
    }

    [Fact]
    public void Asia_Ho_Chi_Minh_has_no_dst_shift()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
            "Asia/Ho_Chi_Minh");

        Assert.Equal(
            new DateTimeOffset(2025, 12, 31, 17, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 0));
        Assert.Equal(
            new DateTimeOffset(2026, 1, 1, 17, 0, 0, TimeSpan.Zero),
            _calculator.GetOccurrence(rule, 1));
    }

    [Fact]
    public void NextAfter_returns_the_first_occurrence_at_or_after_the_instant()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 3, 7, 9, 0, 0, DateTimeKind.Unspecified),
            "America/New_York");

        DateTimeOffset? atBoundary = _calculator.NextAfter(
            rule,
            new DateTimeOffset(2026, 3, 8, 13, 0, 0, TimeSpan.Zero),
            out int? occurrenceNumber);

        Assert.Equal(new DateTimeOffset(2026, 3, 8, 13, 0, 0, TimeSpan.Zero), atBoundary);
        Assert.Equal(1, occurrenceNumber);

        DateTimeOffset? afterBoundary = _calculator.NextAfter(
            rule,
            new DateTimeOffset(2026, 3, 8, 13, 0, 1, TimeSpan.Zero),
            out occurrenceNumber);

        Assert.Equal(new DateTimeOffset(2026, 3, 9, 13, 0, 0, TimeSpan.Zero), afterBoundary);
        Assert.Equal(2, occurrenceNumber);
    }

    [Fact]
    public void NextAfter_returns_null_when_max_occurrences_is_reached()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 3, 7, 9, 0, 0, DateTimeKind.Unspecified),
            "America/New_York",
            maxOccurrences: 2);

        DateTimeOffset? next = _calculator.NextAfter(
            rule,
            new DateTimeOffset(2026, 3, 9, 13, 0, 0, TimeSpan.Zero),
            out int? occurrenceNumber);

        Assert.Null(next);
        Assert.Null(occurrenceNumber);
    }

    [Fact]
    public void NextAfter_returns_null_when_end_date_is_reached()
    {
        RecurrenceRule rule = Rule(
            RecurrenceFrequency.Daily,
            new DateTime(2026, 3, 7, 9, 0, 0, DateTimeKind.Unspecified),
            "America/New_York",
            endsOnLocal: new DateOnly(2026, 3, 8));

        DateTimeOffset? next = _calculator.NextAfter(
            rule,
            new DateTimeOffset(2026, 3, 8, 13, 0, 1, TimeSpan.Zero),
            out int? occurrenceNumber);

        Assert.Null(next);
        Assert.Null(occurrenceNumber);
    }

    private static RecurrenceRule Rule(
        RecurrenceFrequency frequency,
        DateTime startLocal,
        string timeZoneId,
        int interval = 1,
        short[]? byWeekdays = null,
        short? byMonthDay = null,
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
            startLocal,
            timeZoneId,
            endsOnLocal,
            maxOccurrences,
            GenerationPolicy.OnSchedule,
            Now).Value;
}
