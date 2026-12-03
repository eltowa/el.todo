using Api.Domain.Organization;
using Api.Domain.Todos;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoTagConfiguration : IEntityTypeConfiguration<TodoTag>
{
    public void Configure(EntityTypeBuilder<TodoTag> builder)
    {
        builder.ToTable("todo_tags", "app");
        builder.HasKey(x => new { x.TodoId, x.TagId });

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TodoId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Tag>()
            .WithMany()
            .HasForeignKey(x => x.TagId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.TaggedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.TagId).HasDatabaseName("ix_todo_tags_tag");
    }
}
