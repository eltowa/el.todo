

namespace Api.Domain.Workspaces;

/// <summary>
/// A workspace-defined role carrying an arbitrary subset of the workspace
/// permissions. Assigned to a member as an additive layer on top of the
/// member's built-in <see cref="WorkspaceRole"/>.
/// </summary>
public sealed class WorkspaceCustomRole
{
    private WorkspaceCustomRole() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string Name { get; private set; } = default!;
    public string? Description { get; private set; }

    /// <summary>Permission names (values of <c>WorkspacePermission</c>), sorted and distinct.</summary>
    public List<string> Permissions { get; private set; } = [];

    public bool IsSystem { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<WorkspaceCustomRole> Create(
        Guid workspaceId,
        string? name,
        string? description,
        IEnumerable<string>? permissions,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty)
        {
            return
                Error.Validation("workspace_required", "A workspace is required.");
        }

        ErrorOr<Normalized> normalized = Normalize(name, description, permissions);
        if (normalized.IsError)
        {
            return normalized.FirstError;
        }

        var role = new WorkspaceCustomRole
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Name = normalized.Value.Name,
            Description = normalized.Value.Description,
            IsSystem = false,
            CreatedAt = now,
            UpdatedAt = now,
            Permissions = normalized.Value.Permissions
        };
        return role;
    }

    public bool Update(
        string? name,
        string? description,
        IEnumerable<string>? permissions,
        DateTimeOffset now)
    {
        ErrorOr<Normalized> normalized = Normalize(name, description, permissions);
        if (normalized.IsError)
        {
            throw new InvalidOperationException(normalized.FirstError.Code);
        }

        Normalized value = normalized.Value;
        bool changed = Name != value.Name
            || Description != value.Description
            || !Permissions.SequenceEqual(value.Permissions);
        if (!changed)
        {
            return false;
        }

        Name = value.Name;
        Description = value.Description;
        Permissions = value.Permissions;
        UpdatedAt = now;
        return true;
    }

    private static ErrorOr<Normalized> Normalize(
        string? name,
        string? description,
        IEnumerable<string>? permissions)
    {
        string? trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 50)
        {
            return
                Error.Validation("role_name_invalid", "Name must contain 1 to 50 characters.");
        }

        string? trimmedDescription = description?.Trim();
        if (trimmedDescription is not null && trimmedDescription.Length > 200)
        {
            return
                Error.Validation("role_description_invalid", "Description cannot exceed 200 characters.");
        }

        var parsed = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string permission in permissions ?? [])
        {
            if (!Enum.TryParse(permission, ignoreCase: false, out WorkspacePermission parsedPermission)
                || !Enum.IsDefined(parsedPermission))
            {
                return
                    Error.Validation("role_permission_invalid", $"Unknown permission '{permission}'.");
            }

            parsed.Add(permission);
        }

        return new Normalized(
            trimmedName,
            string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription,
            parsed.ToList());
    }

    private sealed class Normalized
    {
        public Normalized(string name, string? description, List<string> permissions)
        {
            Name = name;
            Description = description;
            Permissions = permissions;
        }

        public string Name { get; }
        public string? Description { get; }
        public List<string> Permissions { get; }
    }
}
