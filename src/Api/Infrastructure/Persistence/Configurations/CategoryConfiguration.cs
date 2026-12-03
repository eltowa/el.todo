using Api.Domain.Organization;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories", "app", table =>
        {
            table.HasCheckConstraint("ck_cat_name", "char_length(name) BETWEEN 1 AND 50");
            table.HasCheckConstraint("ck_cat_color", "color IS NULL OR color ~ '^#[0-9A-Fa-f]{6}$'");
            table.HasCheckConstraint("ck_cat_scope",
                "((scope = 'Personal' AND owner_user_id IS NOT NULL AND workspace_id IS NULL) OR (scope = 'Workspace' AND workspace_id IS NOT NULL))");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Scope).HasConversion<string>().IsRequired();
        builder.Property(x => x.Color).HasMaxLength(7);
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Api.Domain.Workspaces.Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.WorkspaceId, x.DeletedAt }).HasDatabaseName("ix_categories_scope");
        builder.HasIndex(x => new { x.OwnerUserId, x.DeletedAt }).HasDatabaseName("ix_categories_owner");
    }
}
