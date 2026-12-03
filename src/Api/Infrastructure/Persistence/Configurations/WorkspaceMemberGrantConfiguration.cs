using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class WorkspaceMemberGrantConfiguration : IEntityTypeConfiguration<WorkspaceMemberGrant>
{
    public void Configure(EntityTypeBuilder<WorkspaceMemberGrant> builder)
    {
        builder.ToTable("workspace_member_grants", "app", table =>
        {
            table.HasCheckConstraint("ck_wmg_effect", "effect IN ('Grant','Deny')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Permission).HasConversion<string>().IsRequired();
        builder.Property(x => x.Effect).HasConversion<string>().IsRequired();

        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.MemberUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.GrantedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.WorkspaceId, x.MemberUserId, x.Permission })
            .HasDatabaseName("ux_wmg")
            .IsUnique();
        builder.HasIndex(x => new { x.WorkspaceId, x.MemberUserId })
            .HasDatabaseName("ix_wmg_member");
    }
}
