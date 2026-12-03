using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoCommentConfiguration : IEntityTypeConfiguration<TodoComment>
{
    public void Configure(EntityTypeBuilder<TodoComment> builder)
    {
        builder.ToTable("todo_comments", "app", table =>
        {
            table.HasCheckConstraint("ck_comment_body", "char_length(body) BETWEEN 1 AND 5000");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Body).IsRequired().HasMaxLength(5000);
        builder.Property(x => x.MentionedUserIds)
            .IsRequired()
            .HasColumnType("uuid[]")
            .HasDefaultValueSql("'{}'");
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TodoId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.AuthorUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.DeletedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.TodoId, x.CreatedAt, x.Id })
            .HasDatabaseName("ix_comment_todo")
            .HasFilter("deleted_at IS NULL");
    }
}
