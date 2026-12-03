

namespace Api.Domain.Todos;

public sealed class Subtask
{
    private Subtask() { }

    public Guid Id { get; private set; }
    public Guid TodoId { get; private set; }
    public string Title { get; private set; } = default!;
    public bool IsCompleted { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public int SortOrder { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<Subtask> Create(Guid todoId, string? title, int sortOrder, DateTimeOffset now)
    {
        if (todoId == Guid.Empty)
            return
                Error.Validation("validation_failed", "A parent todo is required.");

        var trimmedTitle = title?.Trim();
        if (string.IsNullOrEmpty(trimmedTitle) || trimmedTitle.Length > 200)
            return
                Error.Validation("validation_failed", "Title must contain 1 to 200 characters.");

        if (sortOrder < 0)
            return
                Error.Validation("validation_failed", "Sort order cannot be negative.");

        return new Subtask
        {
            Id = Guid.CreateVersion7(),
            TodoId = todoId,
            Title = trimmedTitle,
            SortOrder = sortOrder,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool UpdateTitle(string? title, DateTimeOffset now)
    {
        if (IsCompleted) throw new InvalidOperationException("todo_completed");

        var trimmedTitle = title?.Trim();
        if (string.IsNullOrEmpty(trimmedTitle) || trimmedTitle.Length > 200)
            throw new InvalidOperationException("validation_failed");
        if (Title == trimmedTitle) return false;

        Title = trimmedTitle;
        UpdatedAt = now;
        return true;
    }

    public bool SetSortOrder(int sortOrder, DateTimeOffset now)
    {
        if (sortOrder < 0) throw new InvalidOperationException("validation_failed");
        if (SortOrder == sortOrder) return false;
        SortOrder = sortOrder;
        UpdatedAt = now;
        return true;
    }

    public bool Complete(DateTimeOffset now)
    {
        if (IsCompleted) return false;
        IsCompleted = true;
        CompletedAt = now;
        UpdatedAt = now;
        return true;
    }

    public bool Reopen(DateTimeOffset now)
    {
        if (!IsCompleted) return false;
        IsCompleted = false;
        CompletedAt = null;
        UpdatedAt = now;
        return true;
    }
}
