using System;
using System.Net;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202015712_RemainingScopeSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "occurrence_number",
            schema: "app",
            table: "todo_items",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "recurrence_rule_id",
            schema: "app",
            table: "todo_items",
            type: "uuid",
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "display_name",
            schema: "app",
            table: "asp_net_users",
            type: "character varying(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "character varying(100)",
            oldMaxLength: 100);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "anonymized_at",
            schema: "app",
            table: "asp_net_users",
            type: "timestamp with time zone",
            nullable: true);

        // The batched display_name backfill lives in the BackfillDisplayNames migration.

        migrationBuilder.CreateTable(
            name: "idempotency_keys",
            schema: "app",
            columns: table => new
            {
                key = table.Column<string>(type: "text", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                route = table.Column<string>(type: "text", nullable: false),
                response_status = table.Column<int>(type: "integer", nullable: false),
                response_body = table.Column<string>(type: "jsonb", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_idempotency_keys", x => new { x.user_id, x.route, x.key });
            });

        migrationBuilder.CreateTable(
            name: "notification_preferences",
            schema: "app",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                category = table.Column<string>(type: "text", nullable: false),
                in_app_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                email_enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_preferences", x => new { x.user_id, x.category });
                table.ForeignKey(
                    name: "fk_notification_preferences_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "notifications",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                recipient_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                category = table.Column<string>(type: "text", nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                link_path = table.Column<string>(type: "text", nullable: true),
                data = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'"),
                source_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                is_read = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notifications", x => x.id);
                table.CheckConstraint("ck_notif_read", "is_read = (read_at IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_notifications_asp_net_users_recipient_user_id",
                    column: x => x.recipient_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "security_audit_events",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                event_type = table.Column<string>(type: "text", nullable: false),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                subject_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                ip_address = table.Column<IPAddress>(type: "inet", nullable: true),
                correlation_id = table.Column<string>(type: "text", nullable: true),
                data = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_security_audit_events", x => x.id);
            });

        // DB-level insert-only enforcement for audit tables requires the application
        // to connect as a non-owner role. Until that provisioning exists, application
        // code must never update or delete app.security_audit_events or
        // app.workspace_audit_events. No role is created here.

        migrationBuilder.CreateTable(
            name: "subtasks",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                is_completed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_subtasks", x => x.id);
                table.CheckConstraint("ck_subtask_done", "is_completed = (completed_at IS NOT NULL)");
                table.CheckConstraint("ck_subtask_title", "char_length(title) BETWEEN 1 AND 200");
                table.ForeignKey(
                    name: "fk_subtasks_todo_items_todo_id",
                    column: x => x.todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "todo_watchers",
            schema: "app",
            columns: table => new
            {
                todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todo_watchers", x => new { x.todo_id, x.user_id });
                table.ForeignKey(
                    name: "fk_todo_watchers_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_todo_watchers_todo_items_todo_id",
                    column: x => x.todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "workspace_audit_events",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                event_type = table.Column<string>(type: "text", nullable: false),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                subject_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                correlation_id = table.Column<string>(type: "text", nullable: true),
                data = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspace_audit_events", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "workspaces",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                status = table.Column<string>(type: "text", nullable: false, defaultValue: "Active"),
                settings = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'"),
                archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspaces", x => x.id);
                table.CheckConstraint("ck_workspaces_archived", "((status = 'Archived' AND archived_at IS NOT NULL) OR (status <> 'Archived' AND archived_at IS NULL))");
                table.CheckConstraint("ck_workspaces_deleted", "((status = 'Deleted') = (deleted_at IS NOT NULL))");
                table.CheckConstraint("ck_workspaces_desc", "description IS NULL OR char_length(description) <= 1000");
                table.CheckConstraint("ck_workspaces_name", "char_length(name) BETWEEN 1 AND 100");
                table.CheckConstraint("ck_workspaces_status", "status IN ('Active','Archived','Deleted')");
                table.ForeignKey(
                    name: "fk_workspaces_asp_net_users_owner_user_id",
                    column: x => x.owner_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "email_deliveries",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                notification_id = table.Column<Guid>(type: "uuid", nullable: true),
                recipient_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                to_address = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                template_key = table.Column<string>(type: "text", nullable: false),
                locale = table.Column<string>(type: "text", nullable: false, defaultValue: "en"),
                subject = table.Column<string>(type: "text", nullable: false),
                protected_payload = table.Column<byte[]>(type: "bytea", nullable: true),
                status = table.Column<string>(type: "text", nullable: false, defaultValue: "Queued"),
                attempt_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                claimed_by = table.Column<string>(type: "text", nullable: true),
                claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "text", nullable: true),
                provider_message_id = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_email_deliveries", x => x.id);
                table.CheckConstraint("ck_ed_status", "status IN ('Queued','Sending','RetryScheduled','Sent','Failed','Suppressed')");
                table.ForeignKey(
                    name: "fk_email_deliveries_notifications_notification_id",
                    column: x => x.notification_id,
                    principalSchema: "app",
                    principalTable: "notifications",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "categories",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                scope = table.Column<string>(type: "text", nullable: false),
                owner_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_categories", x => x.id);
                table.CheckConstraint("ck_cat_color", "color IS NULL OR color ~ '^#[0-9A-Fa-f]{6}$'");
                table.CheckConstraint("ck_cat_name", "char_length(name) BETWEEN 1 AND 50");
                table.CheckConstraint("ck_cat_scope", "((scope = 'Personal' AND owner_user_id IS NOT NULL AND workspace_id IS NULL) OR (scope = 'Workspace' AND workspace_id IS NOT NULL))");
                table.ForeignKey(
                    name: "fk_categories_asp_net_users_owner_user_id",
                    column: x => x.owner_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_categories_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "recurrence_rules",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                template_todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                frequency = table.Column<string>(type: "text", nullable: false),
                interval_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                by_weekdays = table.Column<short[]>(type: "smallint[]", nullable: true),
                by_month_day = table.Column<short>(type: "smallint", nullable: true),
                start_local = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                time_zone_id = table.Column<string>(type: "text", nullable: false),
                ends_on_local = table.Column<DateOnly>(type: "date", nullable: true),
                max_occurrences = table.Column<int>(type: "integer", nullable: true),
                generation_policy = table.Column<string>(type: "text", nullable: false, defaultValue: "OnSchedule"),
                status = table.Column<string>(type: "text", nullable: false, defaultValue: "Active"),
                occurrences_generated = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                next_occurrence_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                claimed_by = table.Column<string>(type: "text", nullable: true),
                claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "text", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_recurrence_rules", x => x.id);
                table.CheckConstraint("ck_rr_end", "NOT (ends_on_local IS NOT NULL AND max_occurrences IS NOT NULL)");
                table.CheckConstraint("ck_rr_frequency", "frequency IN ('Daily','Weekly','Monthly','Yearly')");
                table.CheckConstraint("ck_rr_interval", "interval_count BETWEEN 1 AND 365");
                table.CheckConstraint("ck_rr_policy", "generation_policy IN ('OnSchedule','AfterCompletion')");
                table.CheckConstraint("ck_rr_status", "status IN ('Active','Paused','Ended')");
                table.CheckConstraint("ck_rr_weekdays", "by_weekdays IS NULL OR (array_length(by_weekdays, 1) BETWEEN 1 AND 7 AND by_weekdays <@ ARRAY[1,2,3,4,5,6,7]::smallint[])");
                table.CheckConstraint("ck_rr_weekly", "frequency <> 'Weekly' OR by_weekdays IS NOT NULL");
                table.ForeignKey(
                    name: "fk_recurrence_rules_asp_net_users_owner_user_id",
                    column: x => x.owner_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_recurrence_rules_todo_items_template_todo_id",
                    column: x => x.template_todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_recurrence_rules_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "reminders",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                recipient_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                remind_at_input_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                offset_minutes = table.Column<int>(type: "integer", nullable: true),
                remind_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status = table.Column<string>(type: "text", nullable: false, defaultValue: "Scheduled"),
                claimed_by = table.Column<string>(type: "text", nullable: true),
                claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_reminders", x => x.id);
                table.CheckConstraint("ck_rem_input", "((kind = 'Absolute' AND remind_at_input_utc IS NOT NULL) OR (kind = 'BeforeDue' AND offset_minutes BETWEEN 1 AND 40320))");
                table.CheckConstraint("ck_rem_kind", "kind IN ('Absolute','BeforeDue')");
                table.CheckConstraint("ck_rem_status", "status IN ('Scheduled','Processing','Sent','Cancelled','Skipped','Failed')");
                table.ForeignKey(
                    name: "fk_reminders_asp_net_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_reminders_asp_net_users_recipient_user_id",
                    column: x => x.recipient_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_reminders_todo_items_todo_id",
                    column: x => x.todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_reminders_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "tags",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                scope = table.Column<string>(type: "text", nullable: false),
                owner_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tags", x => x.id);
                table.CheckConstraint("ck_tag_color", "color IS NULL OR color ~ '^#[0-9A-Fa-f]{6}$'");
                table.CheckConstraint("ck_tag_name", "char_length(name) BETWEEN 1 AND 50");
                table.CheckConstraint("ck_tag_scope", "((scope = 'Personal' AND owner_user_id IS NOT NULL AND workspace_id IS NULL) OR (scope = 'Workspace' AND workspace_id IS NOT NULL))");
                table.ForeignKey(
                    name: "fk_tags_asp_net_users_owner_user_id",
                    column: x => x.owner_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tags_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "todo_activities",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                activity_type = table.Column<string>(type: "text", nullable: false),
                data = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'"),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todo_activities", x => x.id);
                table.ForeignKey(
                    name: "fk_todo_activities_todo_items_todo_id",
                    column: x => x.todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_todo_activities_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "todo_assignees",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                assignee_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                assigned_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                unassigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                unassigned_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todo_assignees", x => x.id);
                table.ForeignKey(
                    name: "fk_todo_assignees_asp_net_users_assigned_by_user_id",
                    column: x => x.assigned_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_todo_assignees_asp_net_users_assignee_user_id",
                    column: x => x.assignee_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_todo_assignees_asp_net_users_unassigned_by_user_id",
                    column: x => x.unassigned_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_todo_assignees_todo_items_todo_id",
                    column: x => x.todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_todo_assignees_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "todo_comments",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                author_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                mentioned_user_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false, defaultValueSql: "'{}'"),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todo_comments", x => x.id);
                table.CheckConstraint("ck_comment_body", "char_length(body) BETWEEN 1 AND 5000");
                table.ForeignKey(
                    name: "fk_todo_comments_asp_net_users_author_user_id",
                    column: x => x.author_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_todo_comments_asp_net_users_deleted_by_user_id",
                    column: x => x.deleted_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_todo_comments_todo_items_todo_id",
                    column: x => x.todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_todo_comments_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "workspace_invitations",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                email_normalized = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                role = table.Column<string>(type: "text", nullable: false),
                token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                status = table.Column<string>(type: "text", nullable: false, defaultValue: "Pending"),
                invited_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                accepted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspace_invitations", x => x.id);
                table.CheckConstraint("ck_wi_accept", "((status = 'Accepted') = (accepted_at IS NOT NULL))");
                table.CheckConstraint("ck_wi_email", "char_length(email_normalized) BETWEEN 3 AND 254");
                table.CheckConstraint("ck_wi_resolved", "((status = 'Pending' AND resolved_at IS NULL) OR (status <> 'Pending' AND resolved_at IS NOT NULL))");
                table.CheckConstraint("ck_wi_role", "role IN ('Admin','Member','Guest')");
                table.CheckConstraint("ck_wi_status", "status IN ('Pending','Accepted','Rejected','Cancelled','Expired')");
                table.ForeignKey(
                    name: "fk_workspace_invitations_asp_net_users_accepted_by_user_id",
                    column: x => x.accepted_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_workspace_invitations_asp_net_users_invited_by_user_id",
                    column: x => x.invited_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_workspace_invitations_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "workspace_members",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role = table.Column<string>(type: "text", nullable: false),
                status = table.Column<string>(type: "text", nullable: false, defaultValue: "Active"),
                joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                removed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspace_members", x => x.id);
                table.CheckConstraint("ck_wm_ended", "((status = 'Active') = (ended_at IS NULL))");
                table.CheckConstraint("ck_wm_remover", "(status = 'Removed') OR (removed_by_user_id IS NULL)");
                table.CheckConstraint("ck_wm_role", "role IN ('Owner','Admin','Member','Guest')");
                table.CheckConstraint("ck_wm_status", "status IN ('Active','Removed','Left')");
                table.ForeignKey(
                    name: "fk_workspace_members_asp_net_users_removed_by_user_id",
                    column: x => x.removed_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_workspace_members_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_workspace_members_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "scheduled_occurrences",
            schema: "app",
            columns: table => new
            {
                recurrence_rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                occurrence_number = table.Column<int>(type: "integer", nullable: false),
                scheduled_for_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                generated_todo_id = table.Column<Guid>(type: "uuid", nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                error = table.Column<string>(type: "text", nullable: true),
                generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scheduled_occurrences", x => new { x.recurrence_rule_id, x.occurrence_number });
                table.CheckConstraint("ck_so_status", "status IN ('Generated','Failed','Skipped')");
                table.ForeignKey(
                    name: "fk_scheduled_occurrences_recurrence_rules_recurrence_rule_id",
                    column: x => x.recurrence_rule_id,
                    principalSchema: "app",
                    principalTable: "recurrence_rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_scheduled_occurrences_todo_items_generated_todo_id",
                    column: x => x.generated_todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "todo_tags",
            schema: "app",
            columns: table => new
            {
                todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                tagged_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                tagged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todo_tags", x => new { x.todo_id, x.tag_id });
                table.ForeignKey(
                    name: "fk_todo_tags_asp_net_users_tagged_by_user_id",
                    column: x => x.tagged_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_todo_tags_tags_tag_id",
                    column: x => x.tag_id,
                    principalSchema: "app",
                    principalTable: "tags",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_todo_tags_todo_items_todo_id",
                    column: x => x.todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "todo_comment_revisions",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                comment_id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                revised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todo_comment_revisions", x => x.id);
                table.ForeignKey(
                    name: "fk_todo_comment_revisions_todo_comments_comment_id",
                    column: x => x.comment_id,
                    principalSchema: "app",
                    principalTable: "todo_comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        // The todo_items index changes live in the non-transactional
        // RemainingScopeIndexes migration.

        migrationBuilder.AddCheckConstraint(
            name: "ck_todo_occurrence",
            schema: "app",
            table: "todo_items",
            sql: "((recurrence_rule_id IS NULL) = (occurrence_number IS NULL))");

        migrationBuilder.CreateIndex(
            name: "ix_users_created",
            schema: "app",
            table: "asp_net_users",
            column: "created_at",
            descending: new bool[0]);

        migrationBuilder.CreateIndex(
            name: "ix_users_status",
            schema: "app",
            table: "asp_net_users",
            column: "status",
            filter: "status <> 'Active'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_users_anonymized",
            schema: "app",
            table: "asp_net_users",
            sql: "((status = 'Deleted') = (anonymized_at IS NOT NULL))");

        migrationBuilder.AddCheckConstraint(
            name: "ck_users_avatar",
            schema: "app",
            table: "asp_net_users",
            sql: "avatar_url IS NULL OR char_length(avatar_url) <= 500");

        migrationBuilder.AddCheckConstraint(
            name: "ck_users_deletion",
            schema: "app",
            table: "asp_net_users",
            sql: "(status IN ('PendingDeletion','Deleted') OR deletion_requested_at IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_users_disabled",
            schema: "app",
            table: "asp_net_users",
            sql: "((status = 'Disabled') = (disabled_at IS NOT NULL))");

        migrationBuilder.AddCheckConstraint(
            name: "ck_users_display_name",
            schema: "app",
            table: "asp_net_users",
            sql: "char_length(display_name) <= 100");

        migrationBuilder.AddCheckConstraint(
            name: "ck_users_status",
            schema: "app",
            table: "asp_net_users",
            sql: "status IN ('Active','Disabled','PendingDeletion','Deleted')");

        migrationBuilder.CreateIndex(
            name: "ix_categories_owner",
            schema: "app",
            table: "categories",
            columns: new[] { "owner_user_id", "deleted_at" });

        migrationBuilder.CreateIndex(
            name: "ix_categories_scope",
            schema: "app",
            table: "categories",
            columns: new[] { "workspace_id", "deleted_at" });

        migrationBuilder.CreateIndex(
            name: "ix_ed_due",
            schema: "app",
            table: "email_deliveries",
            column: "next_attempt_at",
            filter: "status IN ('Queued','RetryScheduled')");

        migrationBuilder.CreateIndex(
            name: "ix_ed_recipient",
            schema: "app",
            table: "email_deliveries",
            columns: new[] { "recipient_user_id", "created_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_ed_status",
            schema: "app",
            table: "email_deliveries",
            columns: new[] { "status", "created_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_email_deliveries_notification_id",
            schema: "app",
            table: "email_deliveries",
            column: "notification_id");

        migrationBuilder.CreateIndex(
            name: "ix_idem_created",
            schema: "app",
            table: "idempotency_keys",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "ix_notif_inbox",
            schema: "app",
            table: "notifications",
            columns: new[] { "recipient_user_id", "created_at", "id" },
            descending: new[] { false, true, false });

        migrationBuilder.CreateIndex(
            name: "ix_notif_unread",
            schema: "app",
            table: "notifications",
            column: "recipient_user_id",
            filter: "is_read = false");

        migrationBuilder.CreateIndex(
            name: "ux_notif_dedupe",
            schema: "app",
            table: "notifications",
            columns: new[] { "recipient_user_id", "source_key", "category" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_recurrence_rules_owner_user_id",
            schema: "app",
            table: "recurrence_rules",
            column: "owner_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_recurrence_rules_workspace_id",
            schema: "app",
            table: "recurrence_rules",
            column: "workspace_id");

        migrationBuilder.CreateIndex(
            name: "ix_rr_due",
            schema: "app",
            table: "recurrence_rules",
            column: "next_occurrence_utc",
            filter: "status = 'Active'");

        migrationBuilder.CreateIndex(
            name: "ux_rr_template",
            schema: "app",
            table: "recurrence_rules",
            column: "template_todo_id",
            unique: true,
            filter: "status <> 'Ended'");

        migrationBuilder.CreateIndex(
            name: "ix_rem_due",
            schema: "app",
            table: "reminders",
            column: "remind_at_utc",
            filter: "status = 'Scheduled'");

        migrationBuilder.CreateIndex(
            name: "ix_rem_todo",
            schema: "app",
            table: "reminders",
            column: "todo_id");

        migrationBuilder.CreateIndex(
            name: "ix_reminders_created_by_user_id",
            schema: "app",
            table: "reminders",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_reminders_recipient_user_id",
            schema: "app",
            table: "reminders",
            column: "recipient_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_reminders_workspace_id",
            schema: "app",
            table: "reminders",
            column: "workspace_id");

        migrationBuilder.CreateIndex(
            name: "ux_rem_dedupe",
            schema: "app",
            table: "reminders",
            columns: new[] { "todo_id", "recipient_user_id", "kind", "remind_at_utc" },
            unique: true,
            filter: "status IN ('Scheduled','Processing')");

        migrationBuilder.CreateIndex(
            name: "ix_so_generated",
            schema: "app",
            table: "scheduled_occurrences",
            column: "generated_todo_id",
            filter: "generated_todo_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_sae_subject",
            schema: "app",
            table: "security_audit_events",
            columns: new[] { "subject_user_id", "occurred_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_sae_time",
            schema: "app",
            table: "security_audit_events",
            column: "occurred_at",
            descending: new bool[0]);

        migrationBuilder.CreateIndex(
            name: "ix_sae_type",
            schema: "app",
            table: "security_audit_events",
            columns: new[] { "event_type", "occurred_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_subtask_todo",
            schema: "app",
            table: "subtasks",
            columns: new[] { "todo_id", "sort_order" });

        migrationBuilder.CreateIndex(
            name: "ix_tags_owner",
            schema: "app",
            table: "tags",
            columns: new[] { "owner_user_id", "deleted_at" });

        migrationBuilder.CreateIndex(
            name: "ix_tags_scope",
            schema: "app",
            table: "tags",
            columns: new[] { "workspace_id", "deleted_at" });

        migrationBuilder.CreateIndex(
            name: "ix_activity_todo",
            schema: "app",
            table: "todo_activities",
            columns: new[] { "todo_id", "occurred_at", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_activity_ws",
            schema: "app",
            table: "todo_activities",
            columns: new[] { "workspace_id", "occurred_at" },
            descending: new[] { false, true },
            filter: "workspace_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_assignee_todo",
            schema: "app",
            table: "todo_assignees",
            column: "todo_id",
            filter: "unassigned_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_assignee_user",
            schema: "app",
            table: "todo_assignees",
            columns: new[] { "assignee_user_id", "workspace_id" },
            filter: "unassigned_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_todo_assignees_assigned_by_user_id",
            schema: "app",
            table: "todo_assignees",
            column: "assigned_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_todo_assignees_unassigned_by_user_id",
            schema: "app",
            table: "todo_assignees",
            column: "unassigned_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_todo_assignees_workspace_id",
            schema: "app",
            table: "todo_assignees",
            column: "workspace_id");

        migrationBuilder.CreateIndex(
            name: "ux_assignee_active",
            schema: "app",
            table: "todo_assignees",
            columns: new[] { "todo_id", "assignee_user_id" },
            unique: true,
            filter: "unassigned_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_comment_revision",
            schema: "app",
            table: "todo_comment_revisions",
            columns: new[] { "comment_id", "revised_at" });

        migrationBuilder.CreateIndex(
            name: "ix_comment_todo",
            schema: "app",
            table: "todo_comments",
            columns: new[] { "todo_id", "created_at", "id" },
            filter: "deleted_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_todo_comments_author_user_id",
            schema: "app",
            table: "todo_comments",
            column: "author_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_todo_comments_deleted_by_user_id",
            schema: "app",
            table: "todo_comments",
            column: "deleted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_todo_comments_workspace_id",
            schema: "app",
            table: "todo_comments",
            column: "workspace_id");

        migrationBuilder.CreateIndex(
            name: "ix_todo_tags_tag",
            schema: "app",
            table: "todo_tags",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_todo_tags_tagged_by_user_id",
            schema: "app",
            table: "todo_tags",
            column: "tagged_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_watcher_user",
            schema: "app",
            table: "todo_watchers",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_wae_type",
            schema: "app",
            table: "workspace_audit_events",
            columns: new[] { "workspace_id", "event_type", "occurred_at" },
            descending: new[] { false, false, true });

        migrationBuilder.CreateIndex(
            name: "ix_wae_ws_time",
            schema: "app",
            table: "workspace_audit_events",
            columns: new[] { "workspace_id", "occurred_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_wi_email",
            schema: "app",
            table: "workspace_invitations",
            columns: new[] { "email_normalized", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_wi_expiry",
            schema: "app",
            table: "workspace_invitations",
            column: "expires_at",
            filter: "status = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "ix_workspace_invitations_accepted_by_user_id",
            schema: "app",
            table: "workspace_invitations",
            column: "accepted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_workspace_invitations_invited_by_user_id",
            schema: "app",
            table: "workspace_invitations",
            column: "invited_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ux_wi_pending",
            schema: "app",
            table: "workspace_invitations",
            columns: new[] { "workspace_id", "email_normalized" },
            unique: true,
            filter: "status = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "ux_wi_token",
            schema: "app",
            table: "workspace_invitations",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wm_user",
            schema: "app",
            table: "workspace_members",
            columns: new[] { "user_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_wm_ws_role",
            schema: "app",
            table: "workspace_members",
            columns: new[] { "workspace_id", "role", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_workspace_members_removed_by_user_id",
            schema: "app",
            table: "workspace_members",
            column: "removed_by_user_id");

        // §13.2.2 workspace ownership repair applies only to a prototype-upgrade
        // migration, which is out of scope here: this migration creates the workspace
        // tables empty, so there is no pre-existing ownership data to repair.

        migrationBuilder.CreateIndex(
            name: "ux_wm_active",
            schema: "app",
            table: "workspace_members",
            columns: new[] { "workspace_id", "user_id" },
            unique: true,
            filter: "status = 'Active'");

        migrationBuilder.CreateIndex(
            name: "ux_wm_one_owner",
            schema: "app",
            table: "workspace_members",
            column: "workspace_id",
            unique: true,
            filter: "role = 'Owner' AND status = 'Active'");

        migrationBuilder.CreateIndex(
            name: "ix_workspaces_owner",
            schema: "app",
            table: "workspaces",
            column: "owner_user_id",
            filter: "status <> 'Deleted'");

        migrationBuilder.CreateIndex(
            name: "ix_workspaces_status",
            schema: "app",
            table: "workspaces",
            column: "status",
            filter: "deleted_at IS NULL");

        // Expression indexes and the deferrable subtask ordering constraint cannot be
        // expressed through the EF model, so they are created explicitly.
        migrationBuilder.Sql(
            """
            CREATE UNIQUE INDEX ux_categories_name
                ON app.categories (scope, coalesce(workspace_id, owner_user_id), lower(name))
                WHERE deleted_at IS NULL;

            CREATE UNIQUE INDEX ux_tags_name
                ON app.tags (scope, coalesce(workspace_id, owner_user_id), lower(name))
                WHERE deleted_at IS NULL;

            ALTER TABLE app.subtasks
                ADD CONSTRAINT ux_subtask_sort
                UNIQUE (todo_id, sort_order) DEFERRABLE INITIALLY DEFERRED;
            """);

        // todo_items FKs are added NOT VALID so dirty prototype rows cannot block this
        // migration. They are validated in M-11 (R4), not here.
        migrationBuilder.Sql(
            """
            ALTER TABLE app.todo_items
                ADD CONSTRAINT fk_todo_workspace
                FOREIGN KEY (workspace_id) REFERENCES app.workspaces(id)
                ON DELETE RESTRICT NOT VALID;

            ALTER TABLE app.todo_items
                ADD CONSTRAINT fk_todo_category
                FOREIGN KEY (category_id) REFERENCES app.categories(id)
                ON DELETE SET NULL NOT VALID;

            ALTER TABLE app.todo_items
                ADD CONSTRAINT fk_todo_rule
                FOREIGN KEY (recurrence_rule_id) REFERENCES app.recurrence_rules(id)
                ON DELETE SET NULL NOT VALID;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Objects created with raw SQL above are not tracked by the EF model.
        migrationBuilder.Sql(
            """
            ALTER TABLE app.todo_items DROP CONSTRAINT IF EXISTS fk_todo_workspace;
            ALTER TABLE app.todo_items DROP CONSTRAINT IF EXISTS fk_todo_category;
            ALTER TABLE app.todo_items DROP CONSTRAINT IF EXISTS fk_todo_rule;
            DROP INDEX IF EXISTS app.ux_categories_name;
            DROP INDEX IF EXISTS app.ux_tags_name;
            ALTER TABLE app.subtasks DROP CONSTRAINT IF EXISTS ux_subtask_sort;
            """);

        migrationBuilder.DropTable(
            name: "categories",
            schema: "app");

        migrationBuilder.DropTable(
            name: "email_deliveries",
            schema: "app");

        migrationBuilder.DropTable(
            name: "idempotency_keys",
            schema: "app");

        migrationBuilder.DropTable(
            name: "notification_preferences",
            schema: "app");

        migrationBuilder.DropTable(
            name: "reminders",
            schema: "app");

        migrationBuilder.DropTable(
            name: "scheduled_occurrences",
            schema: "app");

        migrationBuilder.DropTable(
            name: "security_audit_events",
            schema: "app");

        migrationBuilder.DropTable(
            name: "subtasks",
            schema: "app");

        migrationBuilder.DropTable(
            name: "todo_activities",
            schema: "app");

        migrationBuilder.DropTable(
            name: "todo_assignees",
            schema: "app");

        migrationBuilder.DropTable(
            name: "todo_comment_revisions",
            schema: "app");

        migrationBuilder.DropTable(
            name: "todo_tags",
            schema: "app");

        migrationBuilder.DropTable(
            name: "todo_watchers",
            schema: "app");

        migrationBuilder.DropTable(
            name: "workspace_audit_events",
            schema: "app");

        migrationBuilder.DropTable(
            name: "workspace_invitations",
            schema: "app");

        migrationBuilder.DropTable(
            name: "workspace_members",
            schema: "app");

        migrationBuilder.DropTable(
            name: "notifications",
            schema: "app");

        migrationBuilder.DropTable(
            name: "recurrence_rules",
            schema: "app");

        migrationBuilder.DropTable(
            name: "todo_comments",
            schema: "app");

        migrationBuilder.DropTable(
            name: "tags",
            schema: "app");

        migrationBuilder.DropTable(
            name: "workspaces",
            schema: "app");

        migrationBuilder.DropCheckConstraint(
            name: "ck_todo_occurrence",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropIndex(
            name: "ix_users_created",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropIndex(
            name: "ix_users_status",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropCheckConstraint(
            name: "ck_users_anonymized",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropCheckConstraint(
            name: "ck_users_avatar",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropCheckConstraint(
            name: "ck_users_deletion",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropCheckConstraint(
            name: "ck_users_disabled",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropCheckConstraint(
            name: "ck_users_display_name",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropCheckConstraint(
            name: "ck_users_status",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.DropColumn(
            name: "occurrence_number",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropColumn(
            name: "recurrence_rule_id",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropColumn(
            name: "anonymized_at",
            schema: "app",
            table: "asp_net_users");

        migrationBuilder.AlterColumn<string>(
            name: "display_name",
            schema: "app",
            table: "asp_net_users",
            type: "character varying(100)",
            maxLength: 100,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(100)",
            oldMaxLength: 100,
            oldDefaultValue: "");
    }
}
