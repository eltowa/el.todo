using Api.Domain.Workspaces;

using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

[Collection("Postgres")]
[Trait("Category", "WorkspaceLifecycle")]
public sealed class WorkspacePersistenceTests(PostgresApiFixture fixture)
{
    [Fact]
    public async Task ArchiveThenDeleteSatisfiesWorkspaceCheckConstraints()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.CreateVersion7();

        await using var db = fixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.asp_net_users
                (id, display_name, email_confirmed, phone_number_confirmed, two_factor_enabled,
                 lockout_enabled, access_failed_count, created_at, updated_at)
            VALUES ({0}, 'Owner', false, false, false, false, 0, {1}, {1})
            """,
            new object[] { ownerId, now },
            cancellationToken);

        var workspace = Workspace.Create(ownerId, "Team", null, now).Value;
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync(cancellationToken);

        Assert.True(workspace.Archive(now.AddMinutes(1)));
        await db.SaveChangesAsync(cancellationToken);

        Assert.True(workspace.SoftDelete(now.AddMinutes(2)));
        await db.SaveChangesAsync(cancellationToken);

        Assert.Null(workspace.ArchivedAt);
        var stored = await db.Workspaces
            .IgnoreQueryFilters()
            .SingleAsync(x => x.Id == workspace.Id, cancellationToken);
        Assert.Equal(WorkspaceStatus.Deleted, stored.Status);
        Assert.Null(stored.ArchivedAt);
        Assert.Equal(now.AddMinutes(2), stored.DeletedAt);
    }
}
