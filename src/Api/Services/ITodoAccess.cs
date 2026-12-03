using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Services.Workspaces;

namespace Api.Services;

public enum AccessDecision
{
    Allowed,
    Hidden,
    Denied
}

public sealed record TodoAccessResult(
    AccessDecision View,
    AccessDecision Edit,
    AccessDecision Delete,
    Membership? Membership,
    bool IsAssigned);

public interface ITodoAccess
{
    TodoAccessResult Evaluate(TodoItem todo, Membership? membership, bool isAssigned, Guid userId);

    Task<TodoAccessResult> GetAsync(TodoItem todo, Guid userId, CancellationToken ct);

    IQueryable<TodoItem> VisibleTo(IQueryable<TodoItem> todos, Guid userId);
}
