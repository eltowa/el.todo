using Api.Domain.Todos;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class SubtaskConfiguration : IEntityTypeConfiguration<Subtask>
{
    public void Configure(EntityTypeBuilder<Subtask> builder)
    {
        builder.ToTable("subtasks", "app", table =>
        {
            table.HasCheckConstraint("ck_subtask_title", "char_length(title) BETWEEN 1 AND 200");
            table.HasCheckConstraint("ck_subtask_done", "is_completed = (completed_at IS NOT NULL)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.IsCompleted).IsRequired().HasDefaultValue(false);
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TodoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.TodoId, x.SortOrder }).HasDatabaseName("ix_subtask_todo");
    }
}
