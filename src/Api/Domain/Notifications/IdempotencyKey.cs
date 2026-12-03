namespace Api.Domain.Notifications;

public sealed class IdempotencyKey
{
    private IdempotencyKey() { }

    public string Key { get; private set; } = default!;
    public Guid UserId { get; private set; }
    public string Route { get; private set; } = default!;
    public int ResponseStatus { get; private set; }
    public string? ResponseBody { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static IdempotencyKey Create(
        string key,
        Guid userId,
        string route,
        int responseStatus,
        string? responseBody,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("validation_failed");
        if (userId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (string.IsNullOrWhiteSpace(route)) throw new InvalidOperationException("validation_failed");

        return new IdempotencyKey
        {
            Key = key.Trim(),
            UserId = userId,
            Route = route.Trim(),
            ResponseStatus = responseStatus,
            ResponseBody = responseBody,
            CreatedAt = now
        };
    }
}
