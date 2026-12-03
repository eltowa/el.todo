using NodaTime;

namespace Api.Common.Time;

public interface IClockZoneResolver
{
    bool TryGetZone(string? timeZoneId, out DateTimeZone zone);
    DateTimeZone GetZone(string timeZoneId);
    bool IsValid(string? timeZoneId);
}
