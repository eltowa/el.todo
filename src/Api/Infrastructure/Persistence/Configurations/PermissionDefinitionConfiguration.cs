using Api.Domain.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class PermissionDefinitionConfiguration
    : IEntityTypeConfiguration<PermissionDefinition>
{
    public void Configure(EntityTypeBuilder<PermissionDefinition> builder)
    {
        builder.ToTable("permission_definitions", "app", table =>
        {
            table.HasCheckConstraint("ck_permission_name", "char_length(name) BETWEEN 1 AND 100");
            table.HasCheckConstraint("ck_permission_category", "char_length(category) BETWEEN 1 AND 50");
            table.HasCheckConstraint(
                "ck_permission_description",
                "char_length(description) BETWEEN 1 AND 500");
            table.HasCheckConstraint("ck_permission_sort", "sort_order >= 0");
        });

        builder.HasKey(item => item.Name);
        builder.Property(item => item.Name).HasMaxLength(100);
        builder.Property(item => item.Category).IsRequired().HasMaxLength(50);
        builder.Property(item => item.Description).IsRequired().HasMaxLength(500);
        builder.Property(item => item.SortOrder).IsRequired();

        builder.HasData(PermissionCatalog.Definitions);
    }
}
