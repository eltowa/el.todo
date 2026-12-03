using Api.Domain.Notifications;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", "app");
        builder.HasKey(x => new { x.UserId, x.Category });
        builder.Property(x => x.Category).HasConversion<string>().IsRequired();
        builder.Property(x => x.InAppEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(x => x.EmailEnabled).IsRequired().HasDefaultValue(true);

        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
