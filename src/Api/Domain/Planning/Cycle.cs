

namespace Api.Domain.Planning;

/// <summary>A time-boxed sprint for a workspace.</summary>
public sealed class Cycle
{
    private Cycle() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string Name { get; private set; } = default!;
    public DateOnly StartsOn { get; private set; }
    public DateOnly EndsOn { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<Cycle> Create(
        Guid workspaceId,
        string? name,
        DateOnly startsOn,
        DateOnly endsOn,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty)
        {
            return Error.Validation("workspace_required", "A workspace is required.");
        }

        if (!TryNormalize(name, startsOn, endsOn, out string normalizedName, out Error? error))
        {
            return error!.Value;
        }

        return new Cycle
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Name = normalizedName,
            StartsOn = startsOn,
            EndsOn = endsOn,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool Update(string? name, DateOnly startsOn, DateOnly endsOn, DateTimeOffset now)
    {
        if (!TryNormalize(name, startsOn, endsOn, out string normalizedName, out Error? error))
        {
            throw new InvalidOperationException(error!.Value.Code);
        }

        bool changed = Name != normalizedName || StartsOn != startsOn || EndsOn != endsOn;
        if (!changed)
        {
            return false;
        }

        Name = normalizedName;
        StartsOn = startsOn;
        EndsOn = endsOn;
        UpdatedAt = now;
        return true;
    }

    private static bool TryNormalize(string? name, DateOnly startsOn, DateOnly endsOn, out string normalizedName, out Error? error)
    {
        normalizedName = string.Empty;
        error = null;

        string? trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 80)
        {
            error = Error.Validation("cycle_name_invalid", "Name must contain 1 to 80 characters.");
            return false;
        }

        if (endsOn < startsOn)
        {
            error = Error.Validation("cycle_dates_invalid", "The end date cannot be before the start date.");
            return false;
        }

        normalizedName = trimmedName;
        return true;
    }
}
