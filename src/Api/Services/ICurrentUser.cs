namespace Api.Services;

public interface ICurrentUser
{
    Guid? UserId { get; }
    bool IsAuthenticated { get; }
    Guid? SessionId { get; }
    string? Email { get; }
    string TimeZoneId { get; }
    string Locale { get; }
    IReadOnlyList<string> GlobalRoles { get; }
    bool HasMfa { get; }
}
