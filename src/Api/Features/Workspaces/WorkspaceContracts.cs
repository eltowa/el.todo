namespace Api.Features.Workspaces;

public sealed record WorkspaceResponse(
    Guid Id,
    string Name,
    string? Description,
    string Status,
    string MyRole,
    int MemberCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version);

public sealed record WorkspaceGrantResponse(string Permission, string Effect);

public sealed record WorkspaceAccessResponse(
    string Role,
    Guid? CustomRoleId,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<WorkspaceGrantResponse> Grants);

public sealed record WorkspaceMemberResponse(
    Guid UserId,
    string DisplayName,
    string? AvatarUrl,
    string Role,
    string Status,
    DateTimeOffset JoinedAt,
    string? Email);
