using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions", "app");
        builder.HasKey(x => x.Id);
        builder.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.UserId).HasDatabaseName("ix_user_sessions_active")
            .HasFilter("revoked_at IS NULL");
        builder.Property(x => x.SecurityStamp).IsRequired();
        builder.Property(x => x.RefreshTokenHash).HasMaxLength(64);
        builder.HasIndex(x => x.RefreshTokenHash)
            .HasDatabaseName("ux_user_sessions_refresh")
            .IsUnique()
            .HasFilter("refresh_token_hash IS NOT NULL");
        builder.Property(x => x.IpAddress).HasColumnType("inet");
        builder.Property(x => x.UserAgent).HasMaxLength(400);
    }
}
