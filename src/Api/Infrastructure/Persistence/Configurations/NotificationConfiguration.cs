using Api.Domain.Notifications;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", "app", table =>
        {
            table.HasCheckConstraint("ck_notif_read", "is_read = (read_at IS NOT NULL)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Category).HasConversion<string>().IsRequired();
        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Body).IsRequired().HasMaxLength(2000);
        builder.Property(x => x.Data).IsRequired().HasColumnType("jsonb").HasDefaultValueSql("'{}'");
        builder.Property(x => x.SourceKey).IsRequired().HasMaxLength(200);
        builder.Property(x => x.IsRead).IsRequired().HasDefaultValue(false);

        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.RecipientUserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.RecipientUserId, x.SourceKey, x.Category })
            .HasDatabaseName("ux_notif_dedupe")
            .IsUnique();
        builder.HasIndex(x => new { x.RecipientUserId, x.CreatedAt, x.Id })
            .HasDatabaseName("ix_notif_inbox")
            .IsDescending(false, true, false);
        builder.HasIndex(x => x.RecipientUserId)
            .HasDatabaseName("ix_notif_unread")
            .HasFilter("is_read = false");
    }
}
