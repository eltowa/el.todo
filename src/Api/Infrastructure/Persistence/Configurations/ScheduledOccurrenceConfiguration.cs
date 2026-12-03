using Api.Domain.Scheduling;
using Api.Domain.Todos;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class ScheduledOccurrenceConfiguration : IEntityTypeConfiguration<ScheduledOccurrence>
{
    public void Configure(EntityTypeBuilder<ScheduledOccurrence> builder)
    {
        builder.ToTable("scheduled_occurrences", "app", table =>
        {
            table.HasCheckConstraint("ck_so_status", "status IN ('Generated','Failed','Skipped')");
        });

        builder.HasKey(x => new { x.RecurrenceRuleId, x.OccurrenceNumber });
        builder.Property(x => x.Status).HasConversion<string>().IsRequired();

        builder.HasOne<RecurrenceRule>()
            .WithMany()
            .HasForeignKey(x => x.RecurrenceRuleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.GeneratedTodoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.GeneratedTodoId)
            .HasDatabaseName("ix_so_generated")
            .HasFilter("generated_todo_id IS NOT NULL");
    }
}
