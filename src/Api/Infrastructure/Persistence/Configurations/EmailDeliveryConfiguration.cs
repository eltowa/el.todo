using Api.Domain.Notifications;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class EmailDeliveryConfiguration : IEntityTypeConfiguration<EmailDelivery>
{
    public void Configure(EntityTypeBuilder<EmailDelivery> builder)
    {
        builder.ToTable("email_deliveries", "app", table =>
        {
            table.HasCheckConstraint("ck_ed_status",
                "status IN ('Queued','Sending','RetryScheduled','Sent','Failed','Suppressed')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.ToAddress).IsRequired().HasMaxLength(254);
        builder.Property(x => x.TemplateKey).IsRequired();
        builder.Property(x => x.Locale).IsRequired().HasDefaultValue("en");
        builder.Property(x => x.Subject).IsRequired();
        builder.Property(x => x.ProtectedPayload).HasColumnType("bytea");
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .IsRequired()
            .HasDefaultValue(EmailDeliveryStatus.Queued);
        builder.Property(x => x.AttemptCount).IsRequired().HasDefaultValue(0);

        builder.HasOne<Notification>()
            .WithMany()
            .HasForeignKey(x => x.NotificationId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.NextAttemptAt)
            .HasDatabaseName("ix_ed_due")
            .HasFilter("status IN ('Queued','RetryScheduled')");
        builder.HasIndex(x => new { x.Status, x.CreatedAt })
            .HasDatabaseName("ix_ed_status")
            .IsDescending(false, true);
        builder.HasIndex(x => new { x.RecipientUserId, x.CreatedAt })
            .HasDatabaseName("ix_ed_recipient")
            .IsDescending(false, true);
    }
}
