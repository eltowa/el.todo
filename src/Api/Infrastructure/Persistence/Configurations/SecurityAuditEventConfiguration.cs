using Api.Domain.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class SecurityAuditEventConfiguration : IEntityTypeConfiguration<SecurityAuditEvent>
{
    public void Configure(EntityTypeBuilder<SecurityAuditEvent> builder)
    {
        builder.ToTable("security_audit_events", "app");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).IsRequired();
        builder.Property(x => x.IpAddress).HasColumnType("inet");
        builder.Property(x => x.Data).IsRequired().HasColumnType("jsonb").HasDefaultValueSql("'{}'");
        builder.HasIndex(x => x.OccurredAt).HasDatabaseName("ix_sae_time").IsDescending();
        builder.HasIndex(x => new { x.SubjectUserId, x.OccurredAt })
            .HasDatabaseName("ix_sae_subject").IsDescending(false, true);
        builder.HasIndex(x => new { x.EventType, x.OccurredAt })
            .HasDatabaseName("ix_sae_type").IsDescending(false, true);
    }
}
