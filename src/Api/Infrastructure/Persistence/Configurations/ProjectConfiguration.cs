using Api.Domain.Planning;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("projects", "app", table =>
        {
            table.HasCheckConstraint("ck_projects_name", "char_length(name) BETWEEN 1 AND 120");
            table.HasCheckConstraint("ck_projects_description", "description IS NULL OR char_length(description) <= 2000");
            table.HasCheckConstraint("ck_projects_status", "status IN ('Planned','Started','Paused','Completed','Cancelled')");
            table.HasCheckConstraint("ck_projects_color", "color IS NULL OR char_length(color) <= 20");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(120);
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.Color).HasMaxLength(20);
        builder.Property(x => x.Status).HasConversion<string>().IsRequired();
        builder.Property(x => x.TargetDate).HasColumnType("date");
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();
        builder.HasQueryFilter(x => x.DeletedAt == null);

        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.LeadUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.WorkspaceId, x.Status })
            .HasDatabaseName("ix_projects_workspace");
        builder.HasIndex(x => new { x.WorkspaceId, x.Name })
            .HasDatabaseName("ux_projects_name")
            .IsUnique()
            .HasFilter("deleted_at IS NULL");
    }
}
