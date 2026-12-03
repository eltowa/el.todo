using Api.Domain.Collaboration;

namespace Api.Services.Collaboration;

public interface IActivityWriter
{
    void Add(
        Guid todoId,
        Guid? workspaceId,
        Guid actorUserId,
        ActivityType type,
        object? data = null);
}
