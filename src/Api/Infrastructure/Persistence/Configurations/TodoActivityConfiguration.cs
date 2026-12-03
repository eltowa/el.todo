using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Domain.Workspaces;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoActivityConfiguration : IEntityTypeConfiguration<TodoActivity>
{
    public void Configure(EntityTypeBuilder<TodoActivity> builder)
    {
        builder.ToTable("todo_activities", "app");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ActivityType).HasConversion<string>().IsRequired();
        builder.Property(x => x.Data).IsRequired().HasColumnType("jsonb").HasDefaultValueSql("'{}'");

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TodoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TodoId, x.OccurredAt, x.Id }).HasDatabaseName("ix_activity_todo");
        builder.HasIndex(x => new { x.WorkspaceId, x.OccurredAt })
            .HasDatabaseName("ix_activity_ws")
            .HasFilter("workspace_id IS NOT NULL")
            .IsDescending(false, true);
    }
}
