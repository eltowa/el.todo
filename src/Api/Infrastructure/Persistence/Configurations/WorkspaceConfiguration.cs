using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    public void Configure(EntityTypeBuilder<Workspace> builder)
    {
        builder.ToTable("workspaces", "app", table =>
        {
            table.HasCheckConstraint("ck_workspaces_name", "char_length(name) BETWEEN 1 AND 100");
            table.HasCheckConstraint("ck_workspaces_desc",
                "description IS NULL OR char_length(description) <= 1000");
            table.HasCheckConstraint("ck_workspaces_status", "status IN ('Active','Archived','Deleted')");
            table.HasCheckConstraint("ck_workspaces_archived",
                "((status = 'Archived' AND archived_at IS NOT NULL) OR (status <> 'Archived' AND archived_at IS NULL))");
            table.HasCheckConstraint("ck_workspaces_deleted",
                "((status = 'Deleted') = (deleted_at IS NOT NULL))");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.Status).HasConversion<string>().IsRequired().HasDefaultValue(WorkspaceStatus.Active);
        builder.Property(x => x.Settings).IsRequired().HasColumnType("jsonb").HasDefaultValueSql("'{}'");
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.OwnerUserId)
            .HasDatabaseName("ix_workspaces_owner")
            .HasFilter("status <> 'Deleted'");
        builder.HasIndex(x => x.Status)
            .HasDatabaseName("ix_workspaces_status")
            .HasFilter("deleted_at IS NULL");
    }
}
