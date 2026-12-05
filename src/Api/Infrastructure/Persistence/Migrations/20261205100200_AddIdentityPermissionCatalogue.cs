using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205100200_AddIdentityPermissionCatalogue : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "permission_definitions",
            schema: "app",
            columns: table => new
            {
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                category = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_permission_definitions", x => x.name);
                table.CheckConstraint("ck_permission_category", "char_length(category) BETWEEN 1 AND 50");
                table.CheckConstraint("ck_permission_description", "char_length(description) BETWEEN 1 AND 500");
                table.CheckConstraint("ck_permission_name", "char_length(name) BETWEEN 1 AND 100");
                table.CheckConstraint("ck_permission_sort", "sort_order >= 0");
            });

        migrationBuilder.InsertData(
            schema: "app",
            table: "permission_definitions",
            columns: new[] { "name", "category", "description", "sort_order" },
            values: new object[,]
            {
                { "platform.audit.view", "Platform", "View security audit events.", 6 },
                { "platform.email.view", "Platform", "View email delivery records.", 7 },
                { "platform.permissions.manage", "Platform", "Assign permissions to roles and users.", 5 },
                { "platform.permissions.view", "Platform", "View permission definitions and assignments.", 4 },
                { "platform.roles.manage", "Platform", "Assign global Identity roles to users.", 3 },
                { "platform.users.manage", "Platform", "Disable, reactivate or edit platform users.", 2 },
                { "platform.users.view", "Platform", "View platform users.", 1 },
                { "platform.workspaces.audit.view", "Platform", "View workspace audit events.", 8 },
                { "workspace.archive", "Workspace", "Archive or restore a workspace.", 21 },
                { "workspace.comments.create", "Comments", "Comment on todos.", 50 },
                { "workspace.comments.moderate", "Comments", "Edit or delete other members' comments.", 51 },
                { "workspace.delete", "Workspace", "Delete a workspace.", 22 },
                { "workspace.members.invite", "Members", "Invite new workspace members.", 31 },
                { "workspace.members.manage", "Members", "Change roles and remove members.", 32 },
                { "workspace.members.view", "Members", "View workspace members.", 30 },
                { "workspace.organization.manage", "Organization", "Manage categories and tags.", 60 },
                { "workspace.reports.export", "Reports", "Export reports.", 72 },
                { "workspace.reports.members", "Reports", "View per-member report data.", 71 },
                { "workspace.reports.view", "Reports", "View reports.", 70 },
                { "workspace.todos.assign", "Todos", "Assign todos to members.", 45 },
                { "workspace.todos.complete", "Todos", "Complete or reopen todos.", 43 },
                { "workspace.todos.create", "Todos", "Create todos.", 41 },
                { "workspace.todos.delete", "Todos", "Delete or restore todos.", 44 },
                { "workspace.todos.update", "Todos", "Edit todos.", 42 },
                { "workspace.todos.view", "Todos", "View todos.", 40 },
                { "workspace.transfer", "Workspace", "Transfer workspace ownership.", 23 },
                { "workspace.update", "Workspace", "Rename or edit a workspace.", 20 }
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "permission_definitions",
            schema: "app");
    }
}
