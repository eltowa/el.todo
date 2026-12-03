using Api.Domain.Planning;
using Api.Domain.Workspaces;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class CycleConfiguration : IEntityTypeConfiguration<Cycle>
{
    public void Configure(EntityTypeBuilder<Cycle> builder)
    {
        builder.ToTable("cycles", "app", table =>
        {
            table.HasCheckConstraint("ck_cycles_name", "char_length(name) BETWEEN 1 AND 80");
            table.HasCheckConstraint("ck_cycles_dates", "ends_on >= starts_on");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(80);
        builder.Property(x => x.StartsOn).HasColumnType("date");
        builder.Property(x => x.EndsOn).HasColumnType("date");
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.WorkspaceId, x.StartsOn })
            .HasDatabaseName("ix_cycles_workspace");
    }
}
