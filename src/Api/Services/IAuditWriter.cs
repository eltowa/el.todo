using Api.Domain.Identity;
using Api.Domain.Workspaces;

namespace Api.Services;

public interface IAuditWriter
{
    void Security(
        SecurityAuditType type,
        Guid? actorUserId,
        Guid? subjectUserId,
        object? data = null);

    void Workspace(
        Guid workspaceId,
        WorkspaceAuditType type,
        Guid? actorUserId,
        Guid? subjectUserId,
        object? data = null);
}
