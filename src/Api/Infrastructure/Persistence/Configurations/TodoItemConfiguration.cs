using Api.Domain.Organization;
using Api.Domain.Planning;
using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoItemConfiguration : IEntityTypeConfiguration<TodoItem>
{
    public void Configure(EntityTypeBuilder<TodoItem> builder)
    {
        builder.ToTable("todo_items", "app", table =>
        {
            table.HasCheckConstraint("ck_todo_title", "char_length(title) BETWEEN 1 AND 200");
            table.HasCheckConstraint("ck_todo_desc", "description IS NULL OR char_length(description) <= 10000");
            table.HasCheckConstraint("ck_todo_status", "status IN ('Pending','InProgress','Completed')");
            table.HasCheckConstraint("ck_todo_priority", "priority IN ('Low','Medium','High','Urgent')");
            table.HasCheckConstraint("ck_todo_completion",
                "(status = 'Completed' AND completed_at IS NOT NULL) OR (status <> 'Completed' AND completed_at IS NULL)");
            table.HasCheckConstraint("ck_todo_occurrence",
                "((recurrence_rule_id IS NULL) = (occurrence_number IS NULL))");
            table.HasCheckConstraint("ck_todo_estimate",
                "estimate IS NULL OR (estimate >= 0 AND estimate <= 100)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Description).HasMaxLength(10_000);
        builder.Property(x => x.Status).HasConversion<string>().IsRequired();
        builder.Property(x => x.Priority).HasConversion<string>().IsRequired();
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();
        builder.HasQueryFilter(x => x.DeletedAt == null);

        builder.HasIndex(x => new { x.OwnerUserId, x.Status, x.DueAt })
            .HasDatabaseName("ix_todo_personal")
            .HasFilter("workspace_id IS NULL AND deleted_at IS NULL AND archived_at IS NULL");
        builder.HasIndex(x => x.DueAt)
            .HasDatabaseName("ix_todo_due")
            .HasFilter("status <> 'Completed' AND deleted_at IS NULL");
        builder.HasIndex(x => new { x.OwnerUserId, x.CompletedAt })
            .HasDatabaseName("ix_todo_completed")
            .HasFilter("completed_at IS NOT NULL AND deleted_at IS NULL");
        builder.HasIndex(x => new { x.OwnerUserId, x.DeletedAt })
            .HasDatabaseName("ix_todo_deleted")
            .HasFilter("deleted_at IS NOT NULL");
        builder.HasIndex(x => new { x.WorkspaceId, x.Status, x.DueAt })
            .HasDatabaseName("ix_todo_workspace")
            .HasFilter("workspace_id IS NOT NULL AND deleted_at IS NULL AND archived_at IS NULL");
        builder.HasIndex(x => new { x.WorkspaceId, x.OwnerUserId })
            .HasDatabaseName("ix_todo_ws_owner")
            .HasFilter("workspace_id IS NOT NULL");
        builder.HasIndex(x => x.CategoryId)
            .HasDatabaseName("ix_todo_category")
            .HasFilter("category_id IS NOT NULL");
        builder.HasIndex(x => x.ProjectId)
            .HasDatabaseName("ix_todo_project")
            .HasFilter("project_id IS NOT NULL");
        builder.HasIndex(x => x.CycleId)
            .HasDatabaseName("ix_todo_cycle")
            .HasFilter("cycle_id IS NOT NULL");
        builder.HasIndex(x => x.MilestoneId)
            .HasDatabaseName("ix_todo_milestone")
            .HasFilter("milestone_id IS NOT NULL");
        builder.HasIndex(x => new { x.OwnerUserId, x.ArchivedAt })
            .HasDatabaseName("ix_todo_archived")
            .HasFilter("archived_at IS NOT NULL AND deleted_at IS NULL");
        builder.HasIndex(x => new { x.RecurrenceRuleId, x.OccurrenceNumber })
            .HasDatabaseName("ux_todo_occurrence")
            .IsUnique()
            .HasFilter("recurrence_rule_id IS NOT NULL");

        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.CompletedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.DeletedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<RecurrenceRule>()
            .WithMany()
            .HasForeignKey(x => x.RecurrenceRuleId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<ProjectMilestone>()
            .WithMany()
            .HasForeignKey(x => x.MilestoneId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Cycle>()
            .WithMany()
            .HasForeignKey(x => x.CycleId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
