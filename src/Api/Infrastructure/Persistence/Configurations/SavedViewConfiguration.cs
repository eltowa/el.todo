using Api.Domain.Planning;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class SavedViewConfiguration : IEntityTypeConfiguration<SavedView>
{
    public void Configure(EntityTypeBuilder<SavedView> builder)
    {
        builder.ToTable("saved_views", "app", table =>
        {
            table.HasCheckConstraint("ck_saved_views_name", "char_length(name) BETWEEN 1 AND 100");
            table.HasCheckConstraint("ck_saved_views_filter", "char_length(filter) <= 4000");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Filter).IsRequired().HasMaxLength(4000);
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.OwnerUserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.OwnerUserId, x.Name })
            .HasDatabaseName("ix_saved_views_owner");
    }
}
