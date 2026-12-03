using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoAssigneeConfiguration : IEntityTypeConfiguration<TodoAssignee>
{
    public void Configure(EntityTypeBuilder<TodoAssignee> builder)
    {
        builder.ToTable("todo_assignees", "app");
        builder.HasKey(x => x.Id);

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TodoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.AssigneeUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.AssignedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UnassignedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.TodoId, x.AssigneeUserId })
            .HasDatabaseName("ux_assignee_active")
            .IsUnique()
            .HasFilter("unassigned_at IS NULL");
        builder.HasIndex(x => new { x.AssigneeUserId, x.WorkspaceId })
            .HasDatabaseName("ix_assignee_user")
            .HasFilter("unassigned_at IS NULL");
        builder.HasIndex(x => x.TodoId)
            .HasDatabaseName("ix_assignee_todo")
            .HasFilter("unassigned_at IS NULL");
    }
}
