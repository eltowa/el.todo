using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Api.Infrastructure.Persistence.Configurations;

public sealed class WorkspaceInvitationConfiguration : IEntityTypeConfiguration<WorkspaceInvitation>
{
    public void Configure(EntityTypeBuilder<WorkspaceInvitation> builder)
    {
        builder.ToTable("workspace_invitations", "app", table =>
        {
            table.HasCheckConstraint("ck_wi_role", "role IN ('Admin','Member','Guest')");
            table.HasCheckConstraint("ck_wi_status",
                "status IN ('Pending','Accepted','Rejected','Cancelled','Expired')");
            table.HasCheckConstraint("ck_wi_email", "char_length(email_normalized) BETWEEN 3 AND 254");
            table.HasCheckConstraint("ck_wi_accept", "((status = 'Accepted') = (accepted_at IS NOT NULL))");
            table.HasCheckConstraint("ck_wi_resolved",
                "((status = 'Pending' AND resolved_at IS NULL) OR (status <> 'Pending' AND resolved_at IS NOT NULL))");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.EmailNormalized).IsRequired().HasMaxLength(254);
        builder.Property(x => x.Role).HasConversion<string>().IsRequired();
        builder.Property(x => x.TokenHash).IsRequired().HasColumnType("bytea");
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .IsRequired()
            .HasDefaultValue(InvitationStatus.Pending);

        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(x => x.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.InvitedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TodoIdentityUser>()
            .WithMany()
            .HasForeignKey(x => x.AcceptedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.TokenHash).HasDatabaseName("ux_wi_token").IsUnique();
        builder.HasIndex(x => new { x.WorkspaceId, x.EmailNormalized })
            .HasDatabaseName("ux_wi_pending")
            .IsUnique()
            .HasFilter("status = 'Pending'");
        builder.HasIndex(x => new { x.EmailNormalized, x.Status }).HasDatabaseName("ix_wi_email");
        builder.HasIndex(x => x.ExpiresAt)
            .HasDatabaseName("ix_wi_expiry")
            .HasFilter("status = 'Pending'");
    }
}
