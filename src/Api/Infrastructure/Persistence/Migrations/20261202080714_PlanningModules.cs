using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202080714_PlanningModules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "cycle_id",
            schema: "app",
            table: "todo_items",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "estimate",
            schema: "app",
            table: "todo_items",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "milestone_id",
            schema: "app",
            table: "todo_items",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "project_id",
            schema: "app",
            table: "todo_items",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "cycles",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_cycles", x => x.id);
                table.CheckConstraint("ck_cycles_dates", "ends_on >= starts_on");
                table.CheckConstraint("ck_cycles_name", "char_length(name) BETWEEN 1 AND 80");
                table.ForeignKey(
                    name: "fk_cycles_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "favorites",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                entity_type = table.Column<string>(type: "text", nullable: false),
                entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_favorites", x => x.id);
                table.CheckConstraint("ck_favorites_type", "entity_type IN ('Workspace','Project','Cycle','SavedView')");
                table.ForeignKey(
                    name: "fk_favorites_asp_net_users_user_id",
                    column: x => x.user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "projects",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                lead_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                target_date = table.Column<DateOnly>(type: "date", nullable: true),
                color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_projects", x => x.id);
                table.CheckConstraint("ck_projects_color", "color IS NULL OR char_length(color) <= 20");
                table.CheckConstraint("ck_projects_description", "description IS NULL OR char_length(description) <= 2000");
                table.CheckConstraint("ck_projects_name", "char_length(name) BETWEEN 1 AND 120");
                table.CheckConstraint("ck_projects_status", "status IN ('Planned','Started','Paused','Completed','Cancelled')");
                table.ForeignKey(
                    name: "fk_projects_asp_net_users_lead_user_id",
                    column: x => x.lead_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_projects_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "saved_views",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: true),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                filter = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_views", x => x.id);
                table.CheckConstraint("ck_saved_views_filter", "char_length(filter) <= 4000");
                table.CheckConstraint("ck_saved_views_name", "char_length(name) BETWEEN 1 AND 100");
                table.ForeignKey(
                    name: "fk_saved_views_asp_net_users_owner_user_id",
                    column: x => x.owner_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_saved_views_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "todo_relations",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                source_todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                target_todo_id = table.Column<Guid>(type: "uuid", nullable: false),
                relation_type = table.Column<string>(type: "text", nullable: false),
                created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_todo_relations", x => x.id);
                table.CheckConstraint("ck_relations_not_self", "source_todo_id <> target_todo_id");
                table.CheckConstraint("ck_relations_type", "relation_type IN ('Blocks','BlockedBy','RelatesTo','Duplicates')");
                table.ForeignKey(
                    name: "fk_todo_relations_asp_net_users_created_by_user_id",
                    column: x => x.created_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_todo_relations_todo_items_source_todo_id",
                    column: x => x.source_todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_todo_relations_todo_items_target_todo_id",
                    column: x => x.target_todo_id,
                    principalSchema: "app",
                    principalTable: "todo_items",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_milestones",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                target_date = table.Column<DateOnly>(type: "date", nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_milestones", x => x.id);
                table.CheckConstraint("ck_milestones_description", "description IS NULL OR char_length(description) <= 2000");
                table.CheckConstraint("ck_milestones_name", "char_length(name) BETWEEN 1 AND 120");
                table.CheckConstraint("ck_milestones_status", "status IN ('Upcoming','InProgress','Completed')");
                table.ForeignKey(
                    name: "fk_project_milestones_projects_project_id",
                    column: x => x.project_id,
                    principalSchema: "app",
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_todo_cycle",
            schema: "app",
            table: "todo_items",
            column: "cycle_id",
            filter: "cycle_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_todo_milestone",
            schema: "app",
            table: "todo_items",
            column: "milestone_id",
            filter: "milestone_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_todo_project",
            schema: "app",
            table: "todo_items",
            column: "project_id",
            filter: "project_id IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_todo_estimate",
            schema: "app",
            table: "todo_items",
            sql: "estimate IS NULL OR (estimate >= 0 AND estimate <= 100)");

        migrationBuilder.CreateIndex(
            name: "ix_cycles_workspace",
            schema: "app",
            table: "cycles",
            columns: new[] { "workspace_id", "starts_on" });

        migrationBuilder.CreateIndex(
            name: "ux_favorites",
            schema: "app",
            table: "favorites",
            columns: new[] { "user_id", "entity_type", "entity_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_milestones_project",
            schema: "app",
            table: "project_milestones",
            columns: new[] { "project_id", "target_date" });

        migrationBuilder.CreateIndex(
            name: "ix_projects_lead_user_id",
            schema: "app",
            table: "projects",
            column: "lead_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_workspace",
            schema: "app",
            table: "projects",
            columns: new[] { "workspace_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ux_projects_name",
            schema: "app",
            table: "projects",
            columns: new[] { "workspace_id", "name" },
            unique: true,
            filter: "deleted_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_owner",
            schema: "app",
            table: "saved_views",
            columns: new[] { "owner_user_id", "name" });

        migrationBuilder.CreateIndex(
            name: "ix_saved_views_workspace_id",
            schema: "app",
            table: "saved_views",
            column: "workspace_id");

        migrationBuilder.CreateIndex(
            name: "ix_relations_source",
            schema: "app",
            table: "todo_relations",
            columns: new[] { "source_todo_id", "relation_type" });

        migrationBuilder.CreateIndex(
            name: "ix_relations_target",
            schema: "app",
            table: "todo_relations",
            column: "target_todo_id");

        migrationBuilder.CreateIndex(
            name: "ix_todo_relations_created_by_user_id",
            schema: "app",
            table: "todo_relations",
            column: "created_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ux_relations",
            schema: "app",
            table: "todo_relations",
            columns: new[] { "source_todo_id", "target_todo_id", "relation_type" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_todo_items_cycles_cycle_id",
            schema: "app",
            table: "todo_items",
            column: "cycle_id",
            principalSchema: "app",
            principalTable: "cycles",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_todo_items_project_milestones_milestone_id",
            schema: "app",
            table: "todo_items",
            column: "milestone_id",
            principalSchema: "app",
            principalTable: "project_milestones",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_todo_items_projects_project_id",
            schema: "app",
            table: "todo_items",
            column: "project_id",
            principalSchema: "app",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_todo_items_cycles_cycle_id",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropForeignKey(
            name: "fk_todo_items_project_milestones_milestone_id",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropForeignKey(
            name: "fk_todo_items_projects_project_id",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropTable(
            name: "cycles",
            schema: "app");

        migrationBuilder.DropTable(
            name: "favorites",
            schema: "app");

        migrationBuilder.DropTable(
            name: "project_milestones",
            schema: "app");

        migrationBuilder.DropTable(
            name: "saved_views",
            schema: "app");

        migrationBuilder.DropTable(
            name: "todo_relations",
            schema: "app");

        migrationBuilder.DropTable(
            name: "projects",
            schema: "app");

        migrationBuilder.DropIndex(
            name: "ix_todo_cycle",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropIndex(
            name: "ix_todo_milestone",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropIndex(
            name: "ix_todo_project",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropCheckConstraint(
            name: "ck_todo_estimate",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropColumn(
            name: "cycle_id",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropColumn(
            name: "estimate",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropColumn(
            name: "milestone_id",
            schema: "app",
            table: "todo_items");

        migrationBuilder.DropColumn(
            name: "project_id",
            schema: "app",
            table: "todo_items");
    }
}
