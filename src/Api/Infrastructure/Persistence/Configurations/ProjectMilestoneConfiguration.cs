using Api.Domain.Planning;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class ProjectMilestoneConfiguration : IEntityTypeConfiguration<ProjectMilestone>
{
    public void Configure(EntityTypeBuilder<ProjectMilestone> builder)
    {
        builder.ToTable("project_milestones", "app", table =>
        {
            table.HasCheckConstraint("ck_milestones_name", "char_length(name) BETWEEN 1 AND 120");
            table.HasCheckConstraint("ck_milestones_description", "description IS NULL OR char_length(description) <= 2000");
            table.HasCheckConstraint("ck_milestones_status", "status IN ('Upcoming','InProgress','Completed')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(120);
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.Status).HasConversion<string>().IsRequired();
        builder.Property(x => x.TargetDate).HasColumnType("date");
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.ProjectId, x.TargetDate })
            .HasDatabaseName("ix_milestones_project");
    }
}
