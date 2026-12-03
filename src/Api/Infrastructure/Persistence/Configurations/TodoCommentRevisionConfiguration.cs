using Api.Domain.Collaboration;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoCommentRevisionConfiguration : IEntityTypeConfiguration<TodoCommentRevision>
{
    public void Configure(EntityTypeBuilder<TodoCommentRevision> builder)
    {
        builder.ToTable("todo_comment_revisions", "app");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Body).IsRequired().HasMaxLength(5000);

        builder.HasOne<TodoComment>()
            .WithMany()
            .HasForeignKey(x => x.CommentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.CommentId, x.RevisedAt }).HasDatabaseName("ix_comment_revision");
    }
}
