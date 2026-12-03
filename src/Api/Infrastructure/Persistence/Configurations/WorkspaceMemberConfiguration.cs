using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class WorkspaceMemberConfiguration : IEntityTypeConfiguration<WorkspaceMember>
{
    public void Configure(EntityTypeBuilder<WorkspaceMember> builder)
    {
        builder.ToTable("workspace_members", "app", table =>
        {
            table.HasCheckConstraint("ck_wm_role", "role IN ('Owner','Admin','Member','Guest')");
            table.HasCheckConstraint("ck_wm_status", "status IN ('Active','Removed','Left')");
            table.HasCheckConstraint("ck_wm_ended", "((status = 'Active') = (ended_at IS NULL))");
            table.HasCheckConstraint("ck_wm_remover", "(status = 'Removed') OR (removed_by_user_id IS NULL)");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Role).HasConversion<string>().IsRequired();
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .IsRequired()
            .HasDefaultValue(WorkspaceMemberStatus.Active);
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.RemovedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<WorkspaceCustomRole>()
            .WithMany()
            .HasForeignKey(x => x.CustomRoleId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => new { x.WorkspaceId, x.UserId })
            .HasDatabaseName("ux_wm_active")
            .IsUnique()
            .HasFilter("status = 'Active'");
        builder.HasIndex(x => x.WorkspaceId)
            .HasDatabaseName("ux_wm_one_owner")
            .IsUnique()
            .HasFilter("role = 'Owner' AND status = 'Active'");
        builder.HasIndex(x => new { x.UserId, x.Status }).HasDatabaseName("ix_wm_user");
        builder.HasIndex(x => new { x.WorkspaceId, x.Role, x.Status }).HasDatabaseName("ix_wm_ws_role");
        builder.HasIndex(x => x.CustomRoleId).HasDatabaseName("ix_wm_custom_role");
    }
}
