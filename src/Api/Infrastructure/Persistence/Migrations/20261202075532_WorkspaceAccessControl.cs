using System;
using System.Collections.Generic;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202075532_WorkspaceAccessControl : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "custom_role_id",
            schema: "app",
            table: "workspace_members",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "workspace_custom_roles",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                permissions = table.Column<List<string>>(type: "text[]", nullable: false),
                is_system = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspace_custom_roles", x => x.id);
                table.CheckConstraint("ck_wcr_description", "description IS NULL OR char_length(description) <= 200");
                table.CheckConstraint("ck_wcr_name", "char_length(name) BETWEEN 1 AND 50");
                table.ForeignKey(
                    name: "fk_workspace_custom_roles_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "workspace_member_grants",
            schema: "app",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                permission = table.Column<string>(type: "text", nullable: false),
                effect = table.Column<string>(type: "text", nullable: false),
                granted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_workspace_member_grants", x => x.id);
                table.CheckConstraint("ck_wmg_effect", "effect IN ('Grant','Deny')");
                table.ForeignKey(
                    name: "fk_workspace_member_grants_asp_net_users_granted_by_user_id",
                    column: x => x.granted_by_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_workspace_member_grants_asp_net_users_member_user_id",
                    column: x => x.member_user_id,
                    principalSchema: "app",
                    principalTable: "asp_net_users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_workspace_member_grants_workspaces_workspace_id",
                    column: x => x.workspace_id,
                    principalSchema: "app",
                    principalTable: "workspaces",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_wm_custom_role",
            schema: "app",
            table: "workspace_members",
            column: "custom_role_id");

        migrationBuilder.CreateIndex(
            name: "ix_wcr_workspace",
            schema: "app",
            table: "workspace_custom_roles",
            column: "workspace_id");

        migrationBuilder.CreateIndex(
            name: "ux_wcr_name",
            schema: "app",
            table: "workspace_custom_roles",
            columns: new[] { "workspace_id", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_wmg_member",
            schema: "app",
            table: "workspace_member_grants",
            columns: new[] { "workspace_id", "member_user_id" });

        migrationBuilder.CreateIndex(
            name: "ix_workspace_member_grants_granted_by_user_id",
            schema: "app",
            table: "workspace_member_grants",
            column: "granted_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_workspace_member_grants_member_user_id",
            schema: "app",
            table: "workspace_member_grants",
            column: "member_user_id");

        migrationBuilder.CreateIndex(
            name: "ux_wmg",
            schema: "app",
            table: "workspace_member_grants",
            columns: new[] { "workspace_id", "member_user_id", "permission" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_workspace_members_workspace_custom_roles_custom_role_id",
            schema: "app",
            table: "workspace_members",
            column: "custom_role_id",
            principalSchema: "app",
            principalTable: "workspace_custom_roles",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_workspace_members_workspace_custom_roles_custom_role_id",
            schema: "app",
            table: "workspace_members");

        migrationBuilder.DropTable(
            name: "workspace_custom_roles",
            schema: "app");

        migrationBuilder.DropTable(
            name: "workspace_member_grants",
            schema: "app");

        migrationBuilder.DropIndex(
            name: "ix_wm_custom_role",
            schema: "app",
            table: "workspace_members");

        migrationBuilder.DropColumn(
            name: "custom_role_id",
            schema: "app",
            table: "workspace_members");
    }
}
