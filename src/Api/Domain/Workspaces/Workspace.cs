

namespace Api.Domain.Workspaces;

public sealed class Workspace
{
    private Workspace() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = default!;
    public string? Description { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public WorkspaceStatus Status { get; private set; }
    public string Settings { get; private set; } = "{}";
    public DateTimeOffset? ArchivedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<Workspace> Create(Guid ownerUserId, string? name, string? description, DateTimeOffset now)
    {
        if (ownerUserId == Guid.Empty)
            return Validation("A workspace owner is required.");

        var trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 100)
            return Validation("Name must contain 1 to 100 characters.");

        var trimmedDescription = description?.Trim();
        if (trimmedDescription is not null && trimmedDescription.Length > 1000)
            return Validation("Description cannot exceed 1,000 characters.");

        return new Workspace
        {
            Id = Guid.CreateVersion7(),
            Name = trimmedName,
            Description = string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription,
            OwnerUserId = ownerUserId,
            Status = WorkspaceStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool Update(string? name, string? description, DateTimeOffset now)
    {
        if (Status is not WorkspaceStatus.Active)
            throw new InvalidOperationException("workspace_archived");

        var trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 100)
            throw new InvalidOperationException("validation_failed");

        var trimmedDescription = description?.Trim();
        if (trimmedDescription is not null && trimmedDescription.Length > 1000)
            throw new InvalidOperationException("validation_failed");

        var nextDescription = string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription;
        if (Name == trimmedName && Description == nextDescription)
            return false;

        Name = trimmedName;
        Description = nextDescription;
        UpdatedAt = now;
        return true;
    }

    public bool Archive(DateTimeOffset now)
    {
        if (Status == WorkspaceStatus.Archived) return false;
        if (Status != WorkspaceStatus.Active) throw new InvalidOperationException("invalid_state_transition");
        Status = WorkspaceStatus.Archived;
        ArchivedAt = now;
        UpdatedAt = now;
        return true;
    }

    public bool SoftDelete(DateTimeOffset now)
    {
        if (Status == WorkspaceStatus.Deleted) return false;
        Status = WorkspaceStatus.Deleted;
        ArchivedAt = null;
        DeletedAt = now;
        UpdatedAt = now;
        return true;
    }

    public void TransferOwnership(Guid newOwnerUserId, DateTimeOffset now)
    {
        if (newOwnerUserId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (newOwnerUserId == OwnerUserId) throw new InvalidOperationException("same_owner");
        if (Status != WorkspaceStatus.Active) throw new InvalidOperationException("invalid_state_transition");
        OwnerUserId = newOwnerUserId;
        UpdatedAt = now;
    }

    private static Error Validation(string detail) => Error.Validation("validation_failed", detail);
}
