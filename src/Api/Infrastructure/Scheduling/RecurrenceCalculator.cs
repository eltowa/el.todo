using Api.Common.Time;
using Api.Domain.Scheduling;
using Api.Services.Scheduling;

using NodaTime;

namespace Api.Infrastructure.Scheduling;

public sealed class RecurrenceCalculator(IClockZoneResolver clockZoneResolver) : IRecurrenceCalculator
{
    private const int MaximumSearchOccurrences = 1_000_000;

    public DateTimeOffset? NextAfter(
        RecurrenceRule rule,
        DateTimeOffset afterUtc,
        out int? occurrenceNumber)
    {
        LocalDateTime start = LocalDateTime.FromDateTime(rule.StartLocal);
        DateTimeZone zone = clockZoneResolver.GetZone(rule.TimeZoneId);

        for (int n = 0; n < MaximumSearchOccurrences; n++)
        {
            LocalDateTime local = OccurrenceLocal(rule, start, n);
            if (rule.MaxOccurrences is int maxOccurrences && n >= maxOccurrences)
            {
                occurrenceNumber = null;
                return null;
            }

            if (rule.EndsOnLocal is DateOnly endsOn && local.Date > LocalDate.FromDateOnly(endsOn))
            {
                occurrenceNumber = null;
                return null;
            }

            DateTimeOffset occurrence = Resolve(local, zone);
            if (occurrence >= afterUtc)
            {
                occurrenceNumber = n;
                return occurrence;
            }
        }

        occurrenceNumber = null;
        return null;
    }

    public DateTimeOffset GetOccurrence(RecurrenceRule rule, int occurrenceNumber)
    {
        if (occurrenceNumber < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(occurrenceNumber));
        }

        LocalDateTime start = LocalDateTime.FromDateTime(rule.StartLocal);
        DateTimeZone zone = clockZoneResolver.GetZone(rule.TimeZoneId);
        return Resolve(OccurrenceLocal(rule, start, occurrenceNumber), zone);
    }

    private static LocalDateTime OccurrenceLocal(
        RecurrenceRule rule,
        LocalDateTime start,
        int occurrenceNumber) =>
        rule.Frequency switch
        {
            RecurrenceFrequency.Daily => start.Date
                .PlusDays(checked(occurrenceNumber * rule.IntervalCount))
                .At(start.TimeOfDay),

            RecurrenceFrequency.Weekly => WeeklyOccurrence(rule, start, occurrenceNumber),
            RecurrenceFrequency.Monthly => MonthlyOccurrence(rule, start, occurrenceNumber),
            RecurrenceFrequency.Yearly => YearlyOccurrence(rule, start, occurrenceNumber),
            _ => throw new ArgumentOutOfRangeException(nameof(rule))
        };

    private static LocalDateTime WeeklyOccurrence(
        RecurrenceRule rule,
        LocalDateTime start,
        int occurrenceNumber)
    {
        short[] weekdays = rule.ByWeekdays
            ?? throw new InvalidOperationException("Weekly recurrence requires weekdays.");

        int startIsoDay = (int)start.Date.DayOfWeek;
        LocalDate firstWeekStart = start.Date.PlusDays(-(startIsoDay - 1));
        int remaining = occurrenceNumber;

        for (int weekIndex = 0; ; weekIndex++)
        {
            LocalDate weekStart = firstWeekStart.PlusWeeks(checked(weekIndex * rule.IntervalCount));
            foreach (short weekday in weekdays)
            {
                LocalDateTime candidate = weekStart.PlusDays(weekday - 1).At(start.TimeOfDay);
                if (candidate < start)
                {
                    continue;
                }

                if (remaining == 0)
                {
                    return candidate;
                }

                remaining--;
            }
        }
    }

    private static LocalDateTime MonthlyOccurrence(
        RecurrenceRule rule,
        LocalDateTime start,
        int occurrenceNumber)
    {
        LocalDate firstOfStartMonth = new(start.Year, start.Month, 1);
        LocalDate month = firstOfStartMonth.PlusMonths(checked(occurrenceNumber * rule.IntervalCount));
        int daysInMonth = CalendarSystem.Iso.GetDaysInMonth(month.Year, month.Month);
        int day = rule.ByMonthDay ?? start.Day;
        if (day == -1 || day > daysInMonth)
        {
            day = daysInMonth;
        }

        return new LocalDate(month.Year, month.Month, day).At(start.TimeOfDay);
    }

    private static LocalDateTime YearlyOccurrence(
        RecurrenceRule rule,
        LocalDateTime start,
        int occurrenceNumber)
    {
        int year = checked(start.Year + occurrenceNumber * rule.IntervalCount);
        int daysInMonth = CalendarSystem.Iso.GetDaysInMonth(year, start.Month);
        int day = Math.Min(start.Day, daysInMonth);
        return new LocalDate(year, start.Month, day).At(start.TimeOfDay);
    }

    private static DateTimeOffset Resolve(LocalDateTime local, DateTimeZone zone) =>
        local.InZoneLeniently(zone).ToDateTimeOffset().ToUniversalTime();
}
