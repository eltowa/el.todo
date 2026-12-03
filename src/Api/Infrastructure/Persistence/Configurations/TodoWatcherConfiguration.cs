using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoWatcherConfiguration : IEntityTypeConfiguration<TodoWatcher>
{
    public void Configure(EntityTypeBuilder<TodoWatcher> builder)
    {
        builder.ToTable("todo_watchers", "app");
        builder.HasKey(x => new { x.TodoId, x.UserId });

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TodoId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.UserId).HasDatabaseName("ix_watcher_user");
    }
}
