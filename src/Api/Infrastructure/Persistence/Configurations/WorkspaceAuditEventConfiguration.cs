using Api.Domain.Workspaces;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class WorkspaceAuditEventConfiguration : IEntityTypeConfiguration<WorkspaceAuditEvent>
{
    public void Configure(EntityTypeBuilder<WorkspaceAuditEvent> builder)
    {
        builder.ToTable("workspace_audit_events", "app");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).IsRequired();
        builder.Property(x => x.Data).IsRequired().HasColumnType("jsonb").HasDefaultValueSql("'{}'");
        builder.HasIndex(x => new { x.WorkspaceId, x.OccurredAt })
            .HasDatabaseName("ix_wae_ws_time").IsDescending(false, true);
        builder.HasIndex(x => new { x.WorkspaceId, x.EventType, x.OccurredAt })
            .HasDatabaseName("ix_wae_type").IsDescending(false, false, true);
    }
}
