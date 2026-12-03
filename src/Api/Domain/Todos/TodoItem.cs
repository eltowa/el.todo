using ErrorOr;

namespace Api.Domain.Todos;

public sealed class TodoItem
{
    private TodoItem() { }

    public Guid Id { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public Guid? MilestoneId { get; private set; }
    public Guid? CycleId { get; private set; }
    public int? Estimate { get; private set; }
    public Guid? RecurrenceRuleId { get; private set; }
    public int? OccurrenceNumber { get; private set; }
    public string Title { get; private set; } = default!;
    public string? Description { get; private set; }
    public TodoPriority Priority { get; private set; }
    public TodoStatus Status { get; private set; }
    public DateTimeOffset? DueAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public Guid? CompletedByUserId { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public Guid? DeletedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<TodoItem> Create(
        Guid ownerId,
        string? title,
        string? description,
        TodoPriority priority,
        DateTimeOffset? dueAt,
        DateTimeOffset now)
    {
        return Create(ownerId, null, null, title, description, priority, dueAt, now);
    }

    public static ErrorOr<TodoItem> Create(
        Guid ownerId,
        Guid? workspaceId,
        Guid? categoryId,
        string? title,
        string? description,
        TodoPriority priority,
        DateTimeOffset? dueAt,
        DateTimeOffset now)
    {
        if (ownerId == Guid.Empty)
            return Error.Validation("todo_owner_required", "A todo owner is required.");

        if (workspaceId == Guid.Empty || categoryId == Guid.Empty)
            return Error.Validation("validation_failed", "Workspace and category ids must be valid.");

        var trimmedTitle = title?.Trim();
        if (string.IsNullOrEmpty(trimmedTitle) || trimmedTitle.Length > 200)
            return Error.Validation("todo_title_invalid", "Title must contain 1 to 200 characters.");

        if (description is not null && description.Length > 10_000)
            return Error.Validation("todo_description_invalid", "Description cannot exceed 10,000 characters.");

        return new TodoItem
        {
            Id = Guid.CreateVersion7(),
            OwnerUserId = ownerId,
            WorkspaceId = workspaceId,
            CategoryId = categoryId,
            Title = trimmedTitle,
            Description = description,
            Priority = priority,
            Status = TodoStatus.Pending,
            DueAt = dueAt,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool AssignWorkspace(Guid workspaceId, DateTimeOffset now)
    {
        EnsureNotDeletedOrArchived();
        if (workspaceId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (WorkspaceId == workspaceId) return false;
        if (WorkspaceId is not null) throw new InvalidOperationException("workspace_immutable");
        WorkspaceId = workspaceId;
        UpdatedAt = now;
        return true;
    }

    public bool AssignCategory(Guid categoryId, DateTimeOffset now)
    {
        EnsureNotDeletedOrArchived();
        if (categoryId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (CategoryId == categoryId) return false;
        CategoryId = categoryId;
        UpdatedAt = now;
        return true;
    }

    public bool ClearCategory(DateTimeOffset now)
    {
        EnsureNotDeletedOrArchived();
        if (CategoryId is null) return false;
        CategoryId = null;
        UpdatedAt = now;
        return true;
    }

    public bool SetProject(Guid? projectId, DateTimeOffset now)
    {
        EnsureEditable();
        if (projectId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (ProjectId == projectId) return false;
        ProjectId = projectId;
        UpdatedAt = now;
        return true;
    }

    public bool SetMilestone(Guid? milestoneId, DateTimeOffset now)
    {
        EnsureEditable();
        if (milestoneId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (MilestoneId == milestoneId) return false;
        MilestoneId = milestoneId;
        UpdatedAt = now;
        return true;
    }

    public bool SetCycle(Guid? cycleId, DateTimeOffset now)
    {
        EnsureEditable();
        if (cycleId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (CycleId == cycleId) return false;
        CycleId = cycleId;
        UpdatedAt = now;
        return true;
    }

    public bool SetEstimate(int? estimate, DateTimeOffset now)
    {
        EnsureEditable();
        if (estimate is < 0 or > 100) throw new InvalidOperationException("todo_estimate_invalid");
        if (Estimate == estimate) return false;
        Estimate = estimate;
        UpdatedAt = now;
        return true;
    }

    public bool SetRecurrence(Guid recurrenceRuleId, int occurrenceNumber, DateTimeOffset now)
    {
        EnsureNotDeletedOrArchived();
        if (recurrenceRuleId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        if (occurrenceNumber < 0) throw new InvalidOperationException("validation_failed");
        if (RecurrenceRuleId == recurrenceRuleId && OccurrenceNumber == occurrenceNumber) return false;
        RecurrenceRuleId = recurrenceRuleId;
        OccurrenceNumber = occurrenceNumber;
        UpdatedAt = now;
        return true;
    }

    public bool SetOccurrenceNumber(int occurrenceNumber, DateTimeOffset now)
    {
        EnsureNotDeletedOrArchived();
        if (RecurrenceRuleId is null) throw new InvalidOperationException("validation_failed");
        if (occurrenceNumber < 0) throw new InvalidOperationException("validation_failed");
        if (OccurrenceNumber == occurrenceNumber) return false;
        OccurrenceNumber = occurrenceNumber;
        UpdatedAt = now;
        return true;
    }

    public void UpdateTitle(string? title, DateTimeOffset now)
    {
        EnsureEditable();
        var trimmed = title?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 200)
            throw new InvalidOperationException("todo_title_invalid");
        Title = trimmed;
        UpdatedAt = now;
    }

    public void UpdateDescription(string? description, DateTimeOffset now)
    {
        EnsureEditable();
        if (description is not null && description.Length > 10_000)
            throw new InvalidOperationException("todo_description_invalid");
        Description = description;
        UpdatedAt = now;
    }

    public void UpdatePriority(TodoPriority priority, DateTimeOffset now)
    {
        EnsureEditable();
        Priority = priority;
        UpdatedAt = now;
    }

    public void UpdateStatusForPatch(TodoStatus status, DateTimeOffset now)
    {
        EnsureEditable();
        if (status == TodoStatus.Completed)
            throw new InvalidOperationException("use_complete_endpoint");
        if (Status == TodoStatus.Pending && status == TodoStatus.InProgress)
        {
            Status = TodoStatus.InProgress;
            UpdatedAt = now;
            return;
        }
        if (Status == TodoStatus.InProgress && status == TodoStatus.Pending)
        {
            Status = TodoStatus.Pending;
            UpdatedAt = now;
            return;
        }
        if (Status == status) return;
        throw new InvalidOperationException("invalid_state_transition");
    }

    public void UpdateDueAt(DateTimeOffset? dueAt, DateTimeOffset now)
    {
        EnsureEditable();
        DueAt = dueAt;
        UpdatedAt = now;
    }

    public bool Start(DateTimeOffset now)
    {
        EnsureEditable();
        if (Status == TodoStatus.InProgress) return false;
        if (Status != TodoStatus.Pending) throw new InvalidOperationException("invalid_state_transition");
        Status = TodoStatus.InProgress;
        UpdatedAt = now;
        return true;
    }

    public bool Complete(Guid userId, DateTimeOffset now)
    {
        EnsureNotDeletedOrArchived();
        if (Status == TodoStatus.Completed) return false;
        if (Status is not (TodoStatus.Pending or TodoStatus.InProgress))
            throw new InvalidOperationException("invalid_state_transition");
        Status = TodoStatus.Completed;
        CompletedAt = now;
        CompletedByUserId = userId;
        UpdatedAt = now;
        return true;
    }

    public bool Reopen(DateTimeOffset now)
    {
        EnsureNotDeletedOrArchived();
        if (Status != TodoStatus.Completed) return false;
        Status = TodoStatus.Pending;
        CompletedAt = null;
        CompletedByUserId = null;
        UpdatedAt = now;
        return true;
    }

    public bool Archive(DateTimeOffset now)
    {
        if (ArchivedAt is not null) return false;
        if (DeletedAt is not null) throw new InvalidOperationException("invalid_state_transition");
        ArchivedAt = now;
        UpdatedAt = now;
        return true;
    }

    public bool Unarchive(DateTimeOffset now)
    {
        if (ArchivedAt is null) return false;
        if (DeletedAt is not null) throw new InvalidOperationException("invalid_state_transition");
        ArchivedAt = null;
        UpdatedAt = now;
        return true;
    }

    public bool SoftDelete(Guid userId, DateTimeOffset now)
    {
        if (DeletedAt is not null) return false;
        DeletedAt = now;
        DeletedByUserId = userId;
        UpdatedAt = now;
        return true;
    }

    public bool Restore(DateTimeOffset now)
    {
        if (DeletedAt is null) return false;
        if (now > DeletedAt.Value.AddDays(30))
            throw new InvalidOperationException("retention_expired");
        DeletedAt = null;
        DeletedByUserId = null;
        UpdatedAt = now;
        return true;
    }

    private void EnsureEditable()
    {
        EnsureNotDeletedOrArchived();
        if (Status == TodoStatus.Completed)
            throw new InvalidOperationException("todo_completed");
    }

    private void EnsureNotDeletedOrArchived()
    {
        if (DeletedAt is not null) throw new InvalidOperationException("invalid_state_transition");
        if (ArchivedAt is not null) throw new InvalidOperationException("todo_archived");
    }
}
