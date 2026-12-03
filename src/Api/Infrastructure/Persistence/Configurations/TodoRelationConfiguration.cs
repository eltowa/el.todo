using Api.Domain.Planning;
using Api.Domain.Todos;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class TodoRelationConfiguration : IEntityTypeConfiguration<TodoRelation>
{
    public void Configure(EntityTypeBuilder<TodoRelation> builder)
    {
        builder.ToTable("todo_relations", "app", table =>
        {
            table.HasCheckConstraint("ck_relations_type", "relation_type IN ('Blocks','BlockedBy','RelatesTo','Duplicates')");
            table.HasCheckConstraint("ck_relations_not_self", "source_todo_id <> target_todo_id");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.RelationType).HasConversion<string>().IsRequired();

        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.SourceTodoId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TodoItem>()
            .WithMany()
            .HasForeignKey(x => x.TargetTodoId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.SourceTodoId, x.RelationType })
            .HasDatabaseName("ix_relations_source");
        builder.HasIndex(x => x.TargetTodoId)
            .HasDatabaseName("ix_relations_target");
        builder.HasIndex(x => new { x.SourceTodoId, x.TargetTodoId, x.RelationType })
            .HasDatabaseName("ux_relations")
            .IsUnique();
    }
}
