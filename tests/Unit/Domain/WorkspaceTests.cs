using Api.Domain.Workspaces;

using Xunit;

namespace Api.Unit.Domain;

public sealed class WorkspaceTests
{
    private static readonly Guid OwnerId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a11");
    private static readonly Guid OtherId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a12");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateRejectsEmptyName(string name)
    {
        var result = Workspace.Create(OwnerId, name, null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void CreateRejectsNameOverOneHundredCharacters()
    {
        var result = Workspace.Create(OwnerId, new string('x', 101), null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void CreateRejectsDescriptionOverOneThousandCharacters()
    {
        var result = Workspace.Create(OwnerId, "Workspace", new string('x', 1001), Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void CreateTrimsNameAndStartsActive()
    {
        var result = Workspace.Create(OwnerId, "  Team  ", "  Description  ", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Team", result.Value.Name);
        Assert.Equal(WorkspaceStatus.Active, result.Value.Status);
        Assert.Equal(OwnerId, result.Value.OwnerUserId);
        Assert.NotEqual(Guid.Empty, result.Value.Id);
    }

    [Fact]
    public void ArchiveAndDeleteAreIdempotentAndPairStatusWithTimestamp()
    {
        var workspace = Workspace.Create(OwnerId, "Team", null, Now).Value;

        Assert.True(workspace.Archive(Now));
        Assert.Equal(WorkspaceStatus.Archived, workspace.Status);
        Assert.Equal(Now, workspace.ArchivedAt);
        Assert.False(workspace.Archive(Now.AddMinutes(1)));

        Assert.True(workspace.SoftDelete(Now.AddMinutes(2)));
        Assert.Equal(WorkspaceStatus.Deleted, workspace.Status);
        Assert.Null(workspace.ArchivedAt);
        Assert.Equal(Now.AddMinutes(2), workspace.DeletedAt);
        Assert.False(workspace.SoftDelete(Now.AddMinutes(3)));
    }

    [Fact]
    public void TransferOwnershipRejectsSameOwnerAndEmptyTarget()
    {
        var workspace = Workspace.Create(OwnerId, "Team", null, Now).Value;

        Assert.Throws<InvalidOperationException>(() => workspace.TransferOwnership(Guid.Empty, Now));
        Assert.Throws<InvalidOperationException>(() => workspace.TransferOwnership(OwnerId, Now));

        workspace.TransferOwnership(OtherId, Now);
        Assert.Equal(OtherId, workspace.OwnerUserId);
    }

    [Fact]
    public void OwnerMembershipCanOnlyBeCreatedThroughOwnerFactory()
    {
        var genericOwner = WorkspaceMember.Create(Guid.CreateVersion7(), OwnerId, WorkspaceRole.Owner, Now);
        Assert.False(genericOwner.IsSuccess);
        Assert.Equal("invalid_role", genericOwner.FirstError.Code);

        var owner = WorkspaceMember.CreateOwner(Guid.CreateVersion7(), OwnerId, Now);
        Assert.True(owner.IsSuccess);
        Assert.Equal(WorkspaceRole.Owner, owner.Value.Role);
        Assert.Equal(WorkspaceMemberStatus.Active, owner.Value.Status);
    }

    [Fact]
    public void MemberStatusAndEndedAtMoveTogether()
    {
        var member = WorkspaceMember.CreateOwner(Guid.CreateVersion7(), OwnerId, Now).Value;

        Assert.Throws<InvalidOperationException>(() => member.ChangeRole(WorkspaceRole.Owner, Now));

        Assert.True(member.ChangeRole(WorkspaceRole.Admin, Now));
        Assert.Equal(WorkspaceRole.Admin, member.Role);

        Assert.True(member.Remove(OtherId, Now));
        Assert.Equal(WorkspaceMemberStatus.Removed, member.Status);
        Assert.Equal(Now, member.EndedAt);
        Assert.Equal(OtherId, member.RemovedByUserId);
        Assert.False(member.Remove(OtherId, Now.AddMinutes(1)));
    }

    [Fact]
    public void LeaveSetsEndedAtWithoutRemover()
    {
        var member = WorkspaceMember.Create(Guid.CreateVersion7(), OwnerId, WorkspaceRole.Member, Now).Value;

        Assert.True(member.Leave(Now));
        Assert.Equal(WorkspaceMemberStatus.Left, member.Status);
        Assert.Equal(Now, member.EndedAt);
        Assert.Null(member.RemovedByUserId);
        Assert.False(member.Leave(Now.AddMinutes(1)));
    }

    [Fact]
    public void InvitationCreateRejectsPastExpiryAndOwnerRole()
    {
        var hash = new byte[] { 1, 2, 3 };
        var workspaceId = Guid.CreateVersion7();

        var past = WorkspaceInvitation.Create(workspaceId, "person@example.com", WorkspaceRole.Member, hash, Now, OwnerId, Now);
        Assert.False(past.IsSuccess);
        Assert.Equal("validation_failed", past.FirstError.Code);

        var owner = WorkspaceInvitation.Create(workspaceId, "person@example.com", WorkspaceRole.Owner, hash, Now.AddDays(7), OwnerId, Now);
        Assert.False(owner.IsSuccess);
        Assert.Equal("invalid_role", owner.FirstError.Code);
    }

    [Fact]
    public void InvitationAcceptMarksResolvedAndRejectsExpiredToken()
    {
        var workspaceId = Guid.CreateVersion7();
        var invitation = WorkspaceInvitation.Create(
            workspaceId, "Person@Example.com", WorkspaceRole.Member, new byte[] { 1 }, Now.AddDays(7), OwnerId, Now).Value;

        Assert.Equal("person@example.com", invitation.EmailNormalized);
        Assert.Equal(InvitationStatus.Pending, invitation.Status);

        Assert.True(invitation.Accept(OtherId, Now.AddDays(1)));
        Assert.Equal(InvitationStatus.Accepted, invitation.Status);
        Assert.Equal(OtherId, invitation.AcceptedByUserId);
        Assert.Equal(Now.AddDays(1), invitation.AcceptedAt);
        Assert.Equal(Now.AddDays(1), invitation.ResolvedAt);
        Assert.False(invitation.Accept(OtherId, Now.AddDays(1)));

        var expired = WorkspaceInvitation.Create(
            workspaceId, "other@example.com", WorkspaceRole.Member, new byte[] { 2 }, Now.AddDays(1), OwnerId, Now).Value;
        var exception = Assert.Throws<InvalidOperationException>(() => expired.Accept(OtherId, Now.AddDays(1)));
        Assert.Equal("invitation_expired", exception.Message);
    }

    [Fact]
    public void AcceptOnExpiredInvitationThrowsInvitationExpired()
    {
        var workspaceId = Guid.CreateVersion7();
        var invitation = WorkspaceInvitation.Create(
            workspaceId, "expired@example.com", WorkspaceRole.Member, new byte[] { 1 }, Now.AddDays(7), OwnerId, Now).Value;
        Assert.True(invitation.Expire(Now));

        var exception = Assert.Throws<InvalidOperationException>(() => invitation.Accept(OtherId, Now));
        Assert.Equal("invitation_expired", exception.Message);
    }

    [Fact]
    public void InvitationRejectAndCancelSetResolvedAt()
    {
        var workspaceId = Guid.CreateVersion7();
        var rejected = WorkspaceInvitation.Create(
            workspaceId, "reject@example.com", WorkspaceRole.Member, new byte[] { 1 }, Now.AddDays(7), OwnerId, Now).Value;
        Assert.True(rejected.Reject(Now));
        Assert.Equal(InvitationStatus.Rejected, rejected.Status);
        Assert.Equal(Now, rejected.ResolvedAt);

        var cancelled = WorkspaceInvitation.Create(
            workspaceId, "cancel@example.com", WorkspaceRole.Member, new byte[] { 2 }, Now.AddDays(7), OwnerId, Now).Value;
        Assert.True(cancelled.Cancel(Now));
        Assert.Equal(InvitationStatus.Cancelled, cancelled.Status);
        Assert.Equal(Now, cancelled.ResolvedAt);
    }
}
