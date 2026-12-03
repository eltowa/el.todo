using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202023645_RemainingScopeIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // todo_items index maintenance must not block writes. Every statement runs
        // outside the migration transaction and uses CONCURRENTLY.
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_personal;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_due;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_completed;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_deleted;",
            suppressTransaction: true);

        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_personal
                ON app.todo_items (owner_user_id, status, due_at)
                WHERE workspace_id IS NULL AND deleted_at IS NULL AND archived_at IS NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_due
                ON app.todo_items (due_at)
                WHERE status <> 'Completed' AND deleted_at IS NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_completed
                ON app.todo_items (owner_user_id, completed_at)
                WHERE completed_at IS NOT NULL AND deleted_at IS NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_deleted
                ON app.todo_items (owner_user_id, deleted_at)
                WHERE deleted_at IS NOT NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_workspace
                ON app.todo_items (workspace_id, status, due_at)
                WHERE workspace_id IS NOT NULL AND deleted_at IS NULL AND archived_at IS NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_ws_owner
                ON app.todo_items (workspace_id, owner_user_id)
                WHERE workspace_id IS NOT NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_category
                ON app.todo_items (category_id)
                WHERE category_id IS NOT NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_archived
                ON app.todo_items (owner_user_id, archived_at)
                WHERE archived_at IS NOT NULL AND deleted_at IS NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE UNIQUE INDEX CONCURRENTLY ux_todo_occurrence
                ON app.todo_items (recurrence_rule_id, occurrence_number)
                WHERE recurrence_rule_id IS NOT NULL;
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_search
                ON app.todo_items
                USING gin (to_tsvector('simple', title || ' ' || coalesce(description, '')));
            """,
            suppressTransaction: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_personal;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_due;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_completed;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_deleted;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_workspace;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_ws_owner;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_category;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_archived;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ux_todo_occurrence;",
            suppressTransaction: true);
        migrationBuilder.Sql(
            "DROP INDEX CONCURRENTLY IF EXISTS app.ix_todo_search;",
            suppressTransaction: true);

        // Restore the R1 definitions from 20261201151648_InitialIdentityAndTodos.
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_completed
                ON app.todo_items (owner_user_id, completed_at);
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_deleted
                ON app.todo_items (owner_user_id, deleted_at);
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_due
                ON app.todo_items (due_at);
            """,
            suppressTransaction: true);
        migrationBuilder.Sql(
            """
            CREATE INDEX CONCURRENTLY ix_todo_personal
                ON app.todo_items (owner_user_id, status, due_at);
            """,
            suppressTransaction: true);
    }
}
