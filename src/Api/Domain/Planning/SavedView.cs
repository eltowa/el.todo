using ErrorOr;

namespace Api.Domain.Planning;

/// <summary>A named, persisted filter preset owned by a user.</summary>
public sealed class SavedView
{
    private SavedView() { }

    public Guid Id { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public string Name { get; private set; } = default!;
    public string Filter { get; private set; } = "{}";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<SavedView> Create(
        Guid ownerUserId,
        Guid? workspaceId,
        string? name,
        string? filter,
        DateTimeOffset now)
    {
        if (ownerUserId == Guid.Empty)
        {
            return Error.Validation("validation_failed", "An owner is required.");
        }

        if (!TryNormalize(name, filter, out string normalizedName, out string normalizedFilter, out Error? error))
        {
            return error!.Value;
        }

        return new SavedView
        {
            Id = Guid.CreateVersion7(),
            OwnerUserId = ownerUserId,
            WorkspaceId = workspaceId == Guid.Empty ? null : workspaceId,
            Name = normalizedName,
            Filter = normalizedFilter,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool Update(string? name, string? filter, Guid? workspaceId, DateTimeOffset now)
    {
        if (!TryNormalize(name, filter, out string normalizedName, out string normalizedFilter, out Error? error))
        {
            throw new InvalidOperationException(error!.Value.Code);
        }

        Guid? normalizedWorkspace = workspaceId == Guid.Empty ? null : workspaceId;
        bool changed = Name != normalizedName || Filter != normalizedFilter || WorkspaceId != normalizedWorkspace;
        if (!changed)
        {
            return false;
        }

        Name = normalizedName;
        Filter = normalizedFilter;
        WorkspaceId = normalizedWorkspace;
        UpdatedAt = now;
        return true;
    }

    private static bool TryNormalize(string? name, string? filter, out string normalizedName, out string normalizedFilter, out Error? error)
    {
        normalizedName = string.Empty;
        normalizedFilter = "{}";
        error = null;

        string? trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 100)
        {
            error = Error.Validation("saved_view_name_invalid", "Name must contain 1 to 100 characters.");
            return false;
        }

        string? trimmedFilter = filter?.Trim();
        if (trimmedFilter is not null && trimmedFilter.Length > 4000)
        {
            error = Error.Validation("saved_view_filter_invalid", "Filter cannot exceed 4,000 characters.");
            return false;
        }

        normalizedName = trimmedName;
        normalizedFilter = string.IsNullOrEmpty(trimmedFilter) ? "{}" : trimmedFilter;
        return true;
    }
}
