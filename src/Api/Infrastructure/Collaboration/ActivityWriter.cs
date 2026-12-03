using System.Text.Json;

using Api.Domain.Collaboration;
using Api.Infrastructure.Persistence;
using Api.Services.Collaboration;

namespace Api.Infrastructure.Collaboration;

public sealed class ActivityWriter(AppDbContext db, TimeProvider timeProvider) : IActivityWriter
{
    public void Add(
        Guid todoId,
        Guid? workspaceId,
        Guid actorUserId,
        ActivityType type,
        object? data = null)
    {
        db.TodoActivities.Add(TodoActivity.Create(
            todoId,
            workspaceId,
            actorUserId,
            type,
            data is null ? null : JsonSerializer.Serialize(data),
            timeProvider.GetUtcNow()));
    }
}
