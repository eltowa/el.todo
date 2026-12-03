

namespace Api.Domain.Planning;

/// <summary>A checkpoint inside a project.</summary>
public sealed class ProjectMilestone
{
    private ProjectMilestone() { }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string Name { get; private set; } = default!;
    public string? Description { get; private set; }
    public DateOnly? TargetDate { get; private set; }
    public MilestoneStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<ProjectMilestone> Create(
        Guid workspaceId,
        Guid projectId,
        string? name,
        string? description,
        DateOnly? targetDate,
        MilestoneStatus status,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || projectId == Guid.Empty)
        {
            return Error.Validation("validation_failed", "Project and workspace are required.");
        }

        if (!TryNormalize(name, description, out string normalizedName, out string? normalizedDescription, out Error? error))
        {
            return error!.Value;
        }

        return new ProjectMilestone
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            ProjectId = projectId,
            Name = normalizedName,
            Description = normalizedDescription,
            TargetDate = targetDate,
            Status = status,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool Update(
        string? name,
        string? description,
        DateOnly? targetDate,
        MilestoneStatus status,
        DateTimeOffset now)
    {
        if (!TryNormalize(name, description, out string normalizedName, out string? normalizedDescription, out Error? error))
        {
            throw new InvalidOperationException(error!.Value.Code);
        }

        bool changed = Name != normalizedName
            || Description != normalizedDescription
            || TargetDate != targetDate
            || Status != status;
        if (!changed)
        {
            return false;
        }

        Name = normalizedName;
        Description = normalizedDescription;
        TargetDate = targetDate;
        Status = status;
        UpdatedAt = now;
        return true;
    }

    private static bool TryNormalize(
        string? name,
        string? description,
        out string normalizedName,
        out string? normalizedDescription,
        out Error? error)
    {
        normalizedName = string.Empty;
        normalizedDescription = null;
        error = null;

        string? trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 120)
        {
            error = Error.Validation("milestone_name_invalid", "Name must contain 1 to 120 characters.");
            return false;
        }

        string? trimmedDescription = description?.Trim();
        if (trimmedDescription is not null && trimmedDescription.Length > 2000)
        {
            error = Error.Validation("milestone_description_invalid", "Description cannot exceed 2,000 characters.");
            return false;
        }

        normalizedName = trimmedName;
        normalizedDescription = string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription;
        return true;
    }
}
