using Api.Domain.Planning;

using Xunit;

namespace Unit.Domain;

public sealed class PlanningTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1c01");
    private static readonly Guid UserId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1c02");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Project_rejects_an_invalid_name_and_color()
    {
        Assert.False(Project.Create(WorkspaceId, "", null, ProjectStatus.Planned, null, null, null, Now).IsSuccess);
        Assert.False(Project.Create(WorkspaceId, "Roadmap", null, ProjectStatus.Planned, null, null, "blue", Now).IsSuccess);
    }

    [Fact]
    public void Project_update_tracks_changes()
    {
        Project project = Project.Create(WorkspaceId, "Roadmap", null, ProjectStatus.Planned, null, null, "#4F46E5", Now).Value;

        Assert.False(project.Update("Roadmap", null, ProjectStatus.Planned, null, null, "#4F46E5", Now));
        Assert.True(project.Update("Roadmap 2027", "Q1", ProjectStatus.Started, UserId, new DateOnly(2027, 3, 31), "#4F46E5", Now));
        Assert.Equal(ProjectStatus.Started, project.Status);
        Assert.Equal(UserId, project.LeadUserId);
    }

    [Fact]
    public void Cycle_rejects_reversed_dates()
    {
        var result = Cycle.Create(WorkspaceId, "Sprint 1", new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1), Now);
        Assert.False(result.IsSuccess);
        Assert.Equal("cycle_dates_invalid", result.FirstError.Code);
    }

    [Fact]
    public void Cycle_accepts_a_valid_range()
    {
        Cycle cycle = Cycle.Create(WorkspaceId, "Sprint 1", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 14), Now).Value;
        Assert.Equal(new DateOnly(2026, 12, 14), cycle.EndsOn);
    }

    [Fact]
    public void Todo_relation_rejects_self_links()
    {
        Guid todoId = Guid.CreateVersion7();
        var result = TodoRelation.Create(todoId, todoId, TodoRelationType.Blocks, UserId, Now);
        Assert.False(result.IsSuccess);
        Assert.Equal("relation_self", result.FirstError.Code);
    }

    [Fact]
    public void Todo_relation_is_created_with_the_given_type()
    {
        TodoRelation relation = TodoRelation
            .Create(Guid.CreateVersion7(), Guid.CreateVersion7(), TodoRelationType.BlockedBy, UserId, Now).Value;
        Assert.Equal(TodoRelationType.BlockedBy, relation.RelationType);
    }

    [Fact]
    public void Saved_view_defaults_its_filter_and_validates_the_name()
    {
        Assert.False(SavedView.Create(UserId, null, "  ", null, Now).IsSuccess);
        SavedView view = SavedView.Create(UserId, null, "My open tasks", null, Now).Value;
        Assert.Equal("{}", view.Filter);
    }

    [Fact]
    public void Favorite_requires_a_known_type()
    {
        Assert.False(Favorite.Create(UserId, (FavoriteEntityType)99, Guid.CreateVersion7(), Now).IsSuccess);
        Assert.True(Favorite.Create(UserId, FavoriteEntityType.Project, Guid.CreateVersion7(), Now).IsSuccess);
    }
}
