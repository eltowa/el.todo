using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261205083721_AddJwtRefreshTokens : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "refresh_token_expires_at",
            schema: "app",
            table: "user_sessions",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "refresh_token_hash",
            schema: "app",
            table: "user_sessions",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ux_user_sessions_refresh",
            schema: "app",
            table: "user_sessions",
            column: "refresh_token_hash",
            unique: true,
            filter: "refresh_token_hash IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ux_user_sessions_refresh",
            schema: "app",
            table: "user_sessions");

        migrationBuilder.DropColumn(
            name: "refresh_token_expires_at",
            schema: "app",
            table: "user_sessions");

        migrationBuilder.DropColumn(
            name: "refresh_token_hash",
            schema: "app",
            table: "user_sessions");
    }
}
