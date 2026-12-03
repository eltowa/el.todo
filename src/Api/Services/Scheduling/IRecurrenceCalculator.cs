using Api.Domain.Scheduling;

namespace Api.Services.Scheduling;

public interface IRecurrenceCalculator
{
    DateTimeOffset? NextAfter(RecurrenceRule rule, DateTimeOffset afterUtc, out int? occurrenceNumber);
    DateTimeOffset GetOccurrence(RecurrenceRule rule, int occurrenceNumber);
}
