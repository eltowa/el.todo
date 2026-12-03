using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class RecurrenceRuleConfiguration : IEntityTypeConfiguration<RecurrenceRule>
{
    public void Configure(EntityTypeBuilder<RecurrenceRule> builder)
    {
        builder.ToTable("recurrence_rules", "app", table =>
        {
            table.HasCheckConstraint("ck_rr_frequency", "frequency IN ('Daily','Weekly','Monthly','Yearly')");
            table.HasCheckConstraint("ck_rr_interval", "interval_count BETWEEN 1 AND 365");
            table.HasCheckConstraint("ck_rr_weekly",
                "frequency <> 'Weekly' OR by_weekdays IS NOT NULL");
            table.HasCheckConstraint("ck_rr_policy", "generation_policy IN ('OnSchedule','AfterCompletion')");
            table.HasCheckConstraint("ck_rr_status", "status IN ('Active','Paused','Ended')");
            table.HasCheckConstraint("ck_rr_end",
                "NOT (ends_on_local IS NOT NULL AND max_occurrences IS NOT NULL)");
            table.HasCheckConstraint("ck_rr_weekdays",
                "by_weekdays IS NULL OR (array_length(by_weekdays, 1) BETWEEN 1 AND 7 AND by_weekdays <@ ARRAY[1,2,3,4,5,6,7]::smallint[])");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Frequency).HasConversion<string>().IsRequired();
        builder.Property(x => x.IntervalCount).IsRequired().HasDefaultValue(1);
        builder.Property(x => x.ByWeekdays).HasColumnType("smallint[]");
        builder.Property(x => x.ByMonthDay).HasColumnType("smallint");
        builder.Property(x => x.StartLocal).IsRequired().HasColumnType("timestamp without time zone");
        builder.Property(x => x.TimeZoneId).IsRequired();
        builder.Property(x => x.EndsOnLocal).HasColumnType("date");
        builder.Property(x => x.GenerationPolicy)
            .HasConversion<string>()
            .IsRequired()
            .HasDefaultValue(GenerationPolicy.OnSchedule);
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .IsRequired()
            .HasDefaultValue(RecurrenceRuleStatus.Active);
        builder.Property(x => x.OccurrencesGenerated).IsRequired().HasDefaultValue(0);
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TemplateTodoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.TemplateTodoId)
            .HasDatabaseName("ux_rr_template")
            .IsUnique()
            .HasFilter("status <> 'Ended'");
        builder.HasIndex(x => x.NextOccurrenceUtc)
            .HasDatabaseName("ix_rr_due")
            .HasFilter("status = 'Active'");
    }
}
