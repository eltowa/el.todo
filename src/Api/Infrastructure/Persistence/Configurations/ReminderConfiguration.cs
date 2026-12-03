using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class ReminderConfiguration : IEntityTypeConfiguration<Reminder>
{
    public void Configure(EntityTypeBuilder<Reminder> builder)
    {
        builder.ToTable("reminders", "app", table =>
        {
            table.HasCheckConstraint("ck_rem_kind", "kind IN ('Absolute','BeforeDue')");
            table.HasCheckConstraint("ck_rem_status",
                "status IN ('Scheduled','Processing','Sent','Cancelled','Skipped','Failed')");
            table.HasCheckConstraint("ck_rem_input",
                "((kind = 'Absolute' AND remind_at_input_utc IS NOT NULL) OR (kind = 'BeforeDue' AND offset_minutes BETWEEN 1 AND 40320))");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Kind).HasConversion<string>().IsRequired();
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .IsRequired()
            .HasDefaultValue(ReminderStatus.Scheduled);
        builder.Property(x => x.Attempts).IsRequired().HasDefaultValue(0);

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
            .HasForeignKey(x => x.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.RemindAtUtc)
            .HasDatabaseName("ix_rem_due")
            .HasFilter("status = 'Scheduled'");
        builder.HasIndex(x => x.TodoId).HasDatabaseName("ix_rem_todo");
        builder.HasIndex(x => new { x.TodoId, x.RecipientUserId, x.Kind, x.RemindAtUtc })
            .HasDatabaseName("ux_rem_dedupe")
            .IsUnique()
            .HasFilter("status IN ('Scheduled','Processing')");
    }
}
