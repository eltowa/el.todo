using NodaTime;

namespace Api.Common.Time;

public sealed class NodaTimeClockZoneResolver : IClockZoneResolver
{
    public bool TryGetZone(string? timeZoneId, out DateTimeZone zone)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            zone = DateTimeZone.Utc;
            return false;
        }

        DateTimeZone? resolved = DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId);
        zone = resolved ?? DateTimeZone.Utc;
        return resolved is not null;
    }

    public DateTimeZone GetZone(string timeZoneId) =>
        DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId)
        ?? throw new ArgumentException("The time zone is not known.", nameof(timeZoneId));

    public bool IsValid(string? timeZoneId) => TryGetZone(timeZoneId, out _);
}
