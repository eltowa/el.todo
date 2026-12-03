using Api.Domain.Todos;

namespace Api.Services.Scheduling;

public interface IReminderScheduler
{
    Task OnTodoDueChangedAsync(TodoItem todo, CancellationToken ct);
    Task SkipForTodoAsync(Guid todoId, string reason, CancellationToken ct);
    Task ReinstateForTodoAsync(Guid todoId, CancellationToken ct);
    Task CancelForMemberAsync(Guid workspaceId, Guid userId, CancellationToken ct);
}
