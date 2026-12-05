using Api.Domain.Collaboration;
using Api.Domain.Identity;
using Api.Domain.Notifications;
using Api.Domain.Organization;
using Api.Domain.Planning;
using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence.Configurations;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Api.Infrastructure.Persistence;

public sealed class AppDbContext : IdentityDbContext<TodoIdentityUser, IdentityRole<Guid>, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<TodoItem> TodoItems => Set<TodoItem>();
    public DbSet<Subtask> Subtasks => Set<Subtask>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<SecurityAuditEvent> SecurityAuditEvents => Set<SecurityAuditEvent>();
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();
    public DbSet<WorkspaceCustomRole> WorkspaceCustomRoles => Set<WorkspaceCustomRole>();
    public DbSet<WorkspaceMemberGrant> WorkspaceMemberGrants => Set<WorkspaceMemberGrant>();
    public DbSet<PermissionDefinition> PermissionDefinitions => Set<PermissionDefinition>();
    public DbSet<WorkspaceInvitation> WorkspaceInvitations => Set<WorkspaceInvitation>();
    public DbSet<WorkspaceAuditEvent> WorkspaceAuditEvents => Set<WorkspaceAuditEvent>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<TodoTag> TodoTags => Set<TodoTag>();
    public DbSet<TodoAssignee> TodoAssignees => Set<TodoAssignee>();
    public DbSet<TodoComment> TodoComments => Set<TodoComment>();
    public DbSet<TodoCommentRevision> TodoCommentRevisions => Set<TodoCommentRevision>();
    public DbSet<TodoWatcher> TodoWatchers => Set<TodoWatcher>();
    public DbSet<TodoActivity> TodoActivities => Set<TodoActivity>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<EmailDelivery> EmailDeliveries => Set<EmailDelivery>();
    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();
    public DbSet<RecurrenceRule> RecurrenceRules => Set<RecurrenceRule>();
    public DbSet<ScheduledOccurrence> ScheduledOccurrences => Set<ScheduledOccurrence>();
    public DbSet<Reminder> Reminders => Set<Reminder>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMilestone> ProjectMilestones => Set<ProjectMilestone>();
    public DbSet<Cycle> Cycles => Set<Cycle>();
    public DbSet<TodoRelation> TodoRelations => Set<TodoRelation>();
    public DbSet<SavedView> SavedViews => Set<SavedView>();
    public DbSet<Favorite> Favorites => Set<Favorite>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema("app");
        base.OnModelCreating(builder);
        builder.Entity<TodoIdentityUser>().ToTable("asp_net_users", "app", table =>
        {
            table.HasCheckConstraint("ck_users_display_name", "char_length(display_name) <= 100");
            table.HasCheckConstraint("ck_users_avatar", "avatar_url IS NULL OR char_length(avatar_url) <= 500");
            table.HasCheckConstraint("ck_users_status", "status IN ('Active','Disabled','PendingDeletion','Deleted')");
            table.HasCheckConstraint("ck_users_disabled", "((status = 'Disabled') = (disabled_at IS NOT NULL))");
            table.HasCheckConstraint("ck_users_deletion",
                "(status IN ('PendingDeletion','Deleted') OR deletion_requested_at IS NULL)");
            table.HasCheckConstraint("ck_users_anonymized", "((status = 'Deleted') = (anonymized_at IS NOT NULL))");
        });
        builder.Entity<IdentityRole<Guid>>().ToTable("asp_net_roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("asp_net_user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("asp_net_user_claims");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("asp_net_role_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("asp_net_user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("asp_net_user_tokens");

        builder.ApplyConfiguration(new TodoItemConfiguration());
        builder.ApplyConfiguration(new SubtaskConfiguration());
        builder.ApplyConfiguration(new UserSessionConfiguration());
        builder.ApplyConfiguration(new SecurityAuditEventConfiguration());
        builder.ApplyConfiguration(new WorkspaceConfiguration());
        builder.ApplyConfiguration(new WorkspaceMemberConfiguration());
        builder.ApplyConfiguration(new WorkspaceCustomRoleConfiguration());
        builder.ApplyConfiguration(new WorkspaceMemberGrantConfiguration());
        builder.ApplyConfiguration(new PermissionDefinitionConfiguration());
        builder.ApplyConfiguration(new WorkspaceInvitationConfiguration());
        builder.ApplyConfiguration(new WorkspaceAuditEventConfiguration());
        builder.ApplyConfiguration(new CategoryConfiguration());
        builder.ApplyConfiguration(new TagConfiguration());
        builder.ApplyConfiguration(new TodoTagConfiguration());
        builder.ApplyConfiguration(new TodoAssigneeConfiguration());
        builder.ApplyConfiguration(new TodoCommentConfiguration());
        builder.ApplyConfiguration(new TodoCommentRevisionConfiguration());
        builder.ApplyConfiguration(new TodoWatcherConfiguration());
        builder.ApplyConfiguration(new TodoActivityConfiguration());
        builder.ApplyConfiguration(new NotificationConfiguration());
        builder.ApplyConfiguration(new NotificationPreferenceConfiguration());
        builder.ApplyConfiguration(new EmailDeliveryConfiguration());
        builder.ApplyConfiguration(new IdempotencyKeyConfiguration());
        builder.ApplyConfiguration(new RecurrenceRuleConfiguration());
        builder.ApplyConfiguration(new ScheduledOccurrenceConfiguration());
        builder.ApplyConfiguration(new ReminderConfiguration());
        builder.ApplyConfiguration(new ProjectConfiguration());
        builder.ApplyConfiguration(new ProjectMilestoneConfiguration());
        builder.ApplyConfiguration(new CycleConfiguration());
        builder.ApplyConfiguration(new TodoRelationConfiguration());
        builder.ApplyConfiguration(new SavedViewConfiguration());
        builder.ApplyConfiguration(new FavoriteConfiguration());
        builder.Entity<TodoIdentityUser>(entity =>
        {
            entity.Property(x => x.DisplayName).IsRequired().HasMaxLength(100).HasDefaultValue("");
            entity.Property(x => x.AvatarUrl).HasMaxLength(500);
            entity.Property(x => x.TimeZoneId).IsRequired().HasDefaultValue("UTC");
            entity.Property(x => x.Locale).IsRequired().HasDefaultValue("en");
            entity.Property(x => x.Status).IsRequired().HasDefaultValue("Active");
            entity.HasIndex(x => x.Status)
                .HasDatabaseName("ix_users_status")
                .HasFilter("status <> 'Active'");
            entity.HasIndex(x => x.CreatedAt)
                .HasDatabaseName("ix_users_created")
                .IsDescending();
        });
    }
}
