using Api.Domain.Notifications;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class IdempotencyKeyConfiguration : IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<IdempotencyKey> builder)
    {
        builder.ToTable("idempotency_keys", "app");
        builder.HasKey(x => new { x.UserId, x.Route, x.Key });
        builder.Property(x => x.Key).IsRequired();
        builder.Property(x => x.Route).IsRequired();
        builder.Property(x => x.ResponseBody).HasColumnType("jsonb");
        builder.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_idem_created");
    }
}
