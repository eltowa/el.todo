

namespace Api.Domain.Planning;

/// <summary>A workspace-scoped group of todos with a lead, status and target date.</summary>
public sealed class Project
{
    private Project() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string Name { get; private set; } = default!;
    public string? Description { get; private set; }
    public ProjectStatus Status { get; private set; }
    public Guid? LeadUserId { get; private set; }
    public DateOnly? TargetDate { get; private set; }
    public string? Color { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<Project> Create(
        Guid workspaceId,
        string? name,
        string? description,
        ProjectStatus status,
        Guid? leadUserId,
        DateOnly? targetDate,
        string? color,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty)
        {
            return Error.Validation("workspace_required", "A workspace is required.");
        }

        if (!TryNormalize(name, description, color, out string normalizedName, out string? normalizedDescription, out string? normalizedColor, out Error? error))
        {
            return error!.Value;
        }

        return new Project
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            Name = normalizedName,
            Description = normalizedDescription,
            Status = status,
            LeadUserId = leadUserId == Guid.Empty ? null : leadUserId,
            TargetDate = targetDate,
            Color = normalizedColor,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool Update(
        string? name,
        string? description,
        ProjectStatus status,
        Guid? leadUserId,
        DateOnly? targetDate,
        string? color,
        DateTimeOffset now)
    {
        if (!TryNormalize(name, description, color, out string normalizedName, out string? normalizedDescription, out string? normalizedColor, out Error? error))
        {
            throw new InvalidOperationException(error!.Value.Code);
        }

        Guid? normalizedLead = leadUserId == Guid.Empty ? null : leadUserId;
        bool changed = Name != normalizedName
            || Description != normalizedDescription
            || Status != status
            || LeadUserId != normalizedLead
            || TargetDate != targetDate
            || Color != normalizedColor;
        if (!changed)
        {
            return false;
        }

        Name = normalizedName;
        Description = normalizedDescription;
        Status = status;
        LeadUserId = normalizedLead;
        TargetDate = targetDate;
        Color = normalizedColor;
        UpdatedAt = now;
        return true;
    }

    public bool SoftDelete(DateTimeOffset now)
    {
        if (DeletedAt is not null) return false;
        DeletedAt = now;
        UpdatedAt = now;
        return true;
    }

    private static bool TryNormalize(
        string? name,
        string? description,
        string? color,
        out string normalizedName,
        out string? normalizedDescription,
        out string? normalizedColor,
        out Error? error)
    {
        normalizedName = string.Empty;
        normalizedDescription = null;
        normalizedColor = null;
        error = null;

        string? trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 120)
        {
            error = Error.Validation("project_name_invalid", "Name must contain 1 to 120 characters.");
            return false;
        }

        string? trimmedDescription = description?.Trim();
        if (trimmedDescription is not null && trimmedDescription.Length > 2000)
        {
            error = Error.Validation("project_description_invalid", "Description cannot exceed 2,000 characters.");
            return false;
        }

        string? trimmedColor = color?.Trim();
        if (trimmedColor is not null && (trimmedColor.Length > 20 || !trimmedColor.StartsWith('#')))
        {
            error = Error.Validation("project_color_invalid", "Color must be a hex value such as #4F46E5.");
            return false;
        }

        normalizedName = trimmedName;
        normalizedDescription = string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription;
        normalizedColor = string.IsNullOrEmpty(trimmedColor) ? null : trimmedColor;
        return true;
    }
}
