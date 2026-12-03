using Api.Domain.Planning;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class FavoriteConfiguration : IEntityTypeConfiguration<Favorite>
{
    public void Configure(EntityTypeBuilder<Favorite> builder)
    {
        builder.ToTable("favorites", "app", table =>
        {
            table.HasCheckConstraint("ck_favorites_type", "entity_type IN ('Workspace','Project','Cycle','SavedView')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.EntityType).HasConversion<string>().IsRequired();

        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.UserId, x.EntityType, x.EntityId })
            .HasDatabaseName("ux_favorites")
            .IsUnique();
    }
}
