using Api.Domain.Workspaces;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class WorkspaceCustomRoleConfiguration : IEntityTypeConfiguration<WorkspaceCustomRole>
{
    public void Configure(EntityTypeBuilder<WorkspaceCustomRole> builder)
    {
        builder.ToTable("workspace_custom_roles", "app", table =>
        {
            table.HasCheckConstraint("ck_wcr_name", "char_length(name) BETWEEN 1 AND 50");
            table.HasCheckConstraint("ck_wcr_description", "description IS NULL OR char_length(description) <= 200");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Description).HasMaxLength(200);
        builder.Property(x => x.Permissions)
            .HasColumnName("permissions")
            .IsRequired();
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.WorkspaceId)
            .HasDatabaseName("ix_wcr_workspace");
        builder.HasIndex(x => new { x.WorkspaceId, x.Name })
            .HasDatabaseName("ux_wcr_name")
            .IsUnique();
    }
}
