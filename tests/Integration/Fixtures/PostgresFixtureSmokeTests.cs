using Api.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

using Npgsql;

using Xunit;

namespace Integration.Fixtures;

[Collection("Postgres")]
public sealed class PostgresFixtureSmokeTests(PostgresApiFixture fixture)
{
    private static readonly string[] ExpectedTables =
    [
        "workspaces",
        "workspace_members",
        "categories",
        "todo_comments",
        "recurrence_rules",
        "reminders",
        "notifications",
        "email_deliveries",
        "security_audit_events"
    ];

    private static readonly string[] ExpectedIndexes =
    [
        "ux_wm_one_owner",
        "ux_wm_active",
        "ux_wi_pending",
        "ux_todo_occurrence",
        "ux_rem_dedupe",
        "ux_notif_dedupe",
        "ux_categories_name",
        "ux_tags_name",
        "ux_subtask_sort",
        "ix_todo_search",
        "ix_todo_personal",
        "ix_todo_due",
        "ix_todo_completed",
        "ix_todo_deleted",
        "ix_todo_workspace",
        "ix_todo_ws_owner",
        "ix_todo_category",
        "ix_todo_archived"
    ];

    [Fact]
    public async Task PostgresFixtureSmoke()
    {
        await fixture.ResetAsync(TestContext.Current.CancellationToken);
        await using var db = fixture.CreateContext();

        var cancellationToken = TestContext.Current.CancellationToken;
        Assert.True(await db.Database.CanConnectAsync(cancellationToken));
        var discoveredMigrations = db.Database.GetMigrations();
        var appliedMigrations = await db.Database.GetAppliedMigrationsAsync(cancellationToken);
        Assert.NotEmpty(discoveredMigrations);
        Assert.Equal(discoveredMigrations, appliedMigrations);

        var connection = db.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken);

        var tables = await ReadStringsAsync(
            connection,
            """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = 'app'
            """,
            cancellationToken);
        Assert.All(ExpectedTables, table => Assert.Contains(table, tables));

        var indexes = await ReadStringsAsync(
            connection,
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = 'app'
            """,
            cancellationToken);
        Assert.All(ExpectedIndexes, index => Assert.Contains(index, indexes));

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT udt_name
            FROM information_schema.columns
            WHERE table_schema = 'app'
              AND table_name = 'user_sessions'
              AND column_name = 'ip_address'
            """;
        Assert.Equal("inet", await command.ExecuteScalarAsync(cancellationToken));
    }

    [Fact]
    public async Task MigrationsAreIdempotentWhenAppliedTwice()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        await using var db = fixture.CreateContext();

        var discovered = db.Database.GetMigrations().ToArray();
        await db.Database.MigrateAsync(cancellationToken);
        var afterFirst = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        await db.Database.MigrateAsync(cancellationToken);
        var afterSecond = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();

        Assert.Equal(discovered, afterFirst);
        Assert.Equal(afterFirst, afterSecond);
    }

    [Fact]
    public async Task TodoIndexesAndGinSearchIndexExist()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        await using var db = fixture.CreateContext();

        var indexNames = await ScalarStringsAsync(
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = 'app' AND tablename = 'todo_items'
            """,
            cancellationToken);
        foreach (var expected in new[]
                 {
                     "ix_todo_personal", "ix_todo_due", "ix_todo_completed", "ix_todo_deleted",
                     "ix_todo_workspace", "ix_todo_ws_owner", "ix_todo_category",
                     "ix_todo_archived", "ux_todo_occurrence", "ix_todo_search"
                 })
        {
            Assert.Contains(expected, indexNames);
        }

        var method = await ScalarAsync(
            """
            SELECT am.amname
            FROM pg_class c
            JOIN pg_index i ON i.indexrelid = c.oid
            JOIN pg_am am ON am.oid = c.relam
            WHERE c.relname = 'ix_todo_search'
            """,
            cancellationToken);
        Assert.Equal("gin", method);
    }

    [Fact]
    public async Task WorkspaceOwnerUniquenessIsEnforced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        await using var db = fixture.CreateContext();

        var ownerId = Guid.CreateVersion7();
        var otherUserId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        await InsertUserAsync(db, ownerId, cancellationToken);
        await InsertUserAsync(db, otherUserId, cancellationToken);
        await InsertWorkspaceAsync(db, workspaceId, ownerId, cancellationToken);
        await InsertMemberAsync(db, workspaceId, ownerId, cancellationToken);

        await AssertUniqueViolationAsync(
            db,
            "ux_wm_one_owner",
            """
            INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at)
            VALUES ({0}, {1}, {2}, 'Owner', 'Active', now())
            """,
            Guid.CreateVersion7(), workspaceId, otherUserId);
    }

    [Fact]
    public async Task PendingInvitationUniquenessIsEnforced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        await using var db = fixture.CreateContext();

        var ownerId = Guid.CreateVersion7();
        var workspaceId = Guid.CreateVersion7();
        await InsertUserAsync(db, ownerId, cancellationToken);
        await InsertWorkspaceAsync(db, workspaceId, ownerId, cancellationToken);
        await InsertInvitationAsync(db, workspaceId, ownerId, "person@example.com", new byte[] { 1 }, cancellationToken);

        await AssertUniqueViolationAsync(
            db,
            "ux_wi_pending",
            """
            INSERT INTO app.workspace_invitations
                (id, workspace_id, email_normalized, role, token_hash, status,
                 invited_by_user_id, expires_at, created_at, updated_at)
            VALUES ({0}, {1}, {2}, 'Member', {3}, 'Pending', {4}, now() + interval '7 days', now(), now())
            """,
            Guid.CreateVersion7(), workspaceId, "person@example.com", new byte[] { 2 }, ownerId);
    }

    [Fact]
    public async Task TodoOccurrenceUniquenessIsEnforced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        await using var db = fixture.CreateContext();

        var ownerId = Guid.CreateVersion7();
        var templateTodoId = Guid.CreateVersion7();
        var ruleId = Guid.CreateVersion7();
        await InsertUserAsync(db, ownerId, cancellationToken);
        await InsertTodoAsync(db, templateTodoId, ownerId, cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.recurrence_rules
                (id, template_todo_id, owner_user_id, frequency, interval_count, start_local,
                 time_zone_id, generation_policy, status, occurrences_generated, created_at, updated_at)
            VALUES ({0}, {1}, {2}, 'Daily', 1, now()::timestamp, 'UTC', 'OnSchedule', 'Active', 0, now(), now())
            """,
            new object[] { ruleId, templateTodoId, ownerId },
            cancellationToken);
        await InsertOccurrenceTodoAsync(db, Guid.CreateVersion7(), ownerId, ruleId, 0, cancellationToken);

        await AssertUniqueViolationAsync(
            db,
            "ux_todo_occurrence",
            """
            INSERT INTO app.todo_items
                (id, owner_user_id, title, priority, status, recurrence_rule_id, occurrence_number,
                 created_at, updated_at)
            VALUES ({0}, {1}, 'Occurrence', 'Medium', 'Pending', {2}, {3}, now(), now())
            """,
            Guid.CreateVersion7(), ownerId, ruleId, 0);
    }

    [Fact]
    public async Task ReminderDedupeUniquenessIsEnforced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        await using var db = fixture.CreateContext();

        var ownerId = Guid.CreateVersion7();
        var todoId = Guid.CreateVersion7();
        var remindAt = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
        await InsertUserAsync(db, ownerId, cancellationToken);
        await InsertTodoAsync(db, todoId, ownerId, cancellationToken);
        await InsertReminderAsync(db, todoId, ownerId, remindAt, cancellationToken);

        await AssertUniqueViolationAsync(
            db,
            "ux_rem_dedupe",
            """
            INSERT INTO app.reminders
                (id, todo_id, recipient_user_id, created_by_user_id, kind,
                 remind_at_input_utc, remind_at_utc, status, attempts, created_at, updated_at)
            VALUES ({0}, {1}, {2}, {2}, 'Absolute', {3}, {3}, 'Scheduled', 0, now(), now())
            """,
            Guid.CreateVersion7(), todoId, ownerId, remindAt);
    }

    [Fact]
    public async Task NotificationDedupeUniquenessIsEnforced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await fixture.ResetAsync(cancellationToken);
        await using var db = fixture.CreateContext();

        var userId = Guid.CreateVersion7();
        await InsertUserAsync(db, userId, cancellationToken);
        await InsertNotificationAsync(db, userId, "source:1", cancellationToken);

        await AssertUniqueViolationAsync(
            db,
            "ux_notif_dedupe",
            """
            INSERT INTO app.notifications
                (id, recipient_user_id, category, title, body, source_key, is_read, created_at)
            VALUES ({0}, {1}, 'TaskAssigned', 'Title', 'Body', {2}, false, now())
            """,
            Guid.CreateVersion7(), userId, "source:1");
    }

    private static async Task InsertUserAsync(
        AppDbContext db,
        Guid userId,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.asp_net_users
                (id, display_name, email_confirmed, phone_number_confirmed, two_factor_enabled,
                 lockout_enabled, access_failed_count, created_at, updated_at)
            VALUES ({0}, 'User', false, false, false, false, 0, now(), now())
            """,
            new object[] { userId },
            cancellationToken);

    private static async Task InsertWorkspaceAsync(
        AppDbContext db,
        Guid workspaceId,
        Guid ownerId,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspaces (id, name, owner_user_id, created_at, updated_at) VALUES ({0}, 'Team', {1}, now(), now())",
            new object[] { workspaceId, ownerId },
            cancellationToken);

    private static async Task InsertMemberAsync(
        AppDbContext db,
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at)
            VALUES ({0}, {1}, {2}, 'Owner', 'Active', now())
            """,
            new object[] { Guid.CreateVersion7(), workspaceId, userId },
            cancellationToken);

    private static async Task InsertInvitationAsync(
        AppDbContext db,
        Guid workspaceId,
        Guid invitedByUserId,
        string email,
        byte[] tokenHash,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.workspace_invitations
                (id, workspace_id, email_normalized, role, token_hash, status,
                 invited_by_user_id, expires_at, created_at, updated_at)
            VALUES ({0}, {1}, {2}, 'Member', {3}, 'Pending', {4}, now() + interval '7 days', now(), now())
            """,
            new object[] { Guid.CreateVersion7(), workspaceId, email, tokenHash, invitedByUserId },
            cancellationToken);

    private static async Task InsertTodoAsync(
        AppDbContext db,
        Guid todoId,
        Guid ownerId,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.todo_items (id, owner_user_id, title, priority, status, created_at, updated_at)
            VALUES ({0}, {1}, 'Todo', 'Medium', 'Pending', now(), now())
            """,
            new object[] { todoId, ownerId },
            cancellationToken);

    private static async Task InsertOccurrenceTodoAsync(
        AppDbContext db,
        Guid todoId,
        Guid ownerId,
        Guid ruleId,
        int occurrenceNumber,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.todo_items
                (id, owner_user_id, title, priority, status, recurrence_rule_id, occurrence_number,
                 created_at, updated_at)
            VALUES ({0}, {1}, 'Occurrence', 'Medium', 'Pending', {2}, {3}, now(), now())
            """,
            new object[] { todoId, ownerId, ruleId, occurrenceNumber },
            cancellationToken);

    private static async Task InsertReminderAsync(
        AppDbContext db,
        Guid todoId,
        Guid userId,
        DateTimeOffset remindAt,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.reminders
                (id, todo_id, recipient_user_id, created_by_user_id, kind,
                 remind_at_input_utc, remind_at_utc, status, attempts, created_at, updated_at)
            VALUES ({0}, {1}, {2}, {2}, 'Absolute', {3}, {3}, 'Scheduled', 0, now(), now())
            """,
            new object[] { Guid.CreateVersion7(), todoId, userId, remindAt },
            cancellationToken);

    private static async Task InsertNotificationAsync(
        AppDbContext db,
        Guid userId,
        string sourceKey,
        CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO app.notifications
                (id, recipient_user_id, category, title, body, source_key, is_read, created_at)
            VALUES ({0}, {1}, 'TaskAssigned', 'Title', 'Body', {2}, false, now())
            """,
            new object[] { Guid.CreateVersion7(), userId, sourceKey },
            cancellationToken);

    private static async Task AssertUniqueViolationAsync(
        AppDbContext db,
        string expectedConstraint,
        string sql,
        params object?[] parameters)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => db.Database.ExecuteSqlRawAsync(sql, parameters));
        Assert.Equal(expectedConstraint, exception.ConstraintName);
    }

    private async Task<List<string>> ScalarStringsAsync(
        string sql,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
            values.Add(reader.GetString(0));
        return values;
    }

    private async Task<string?> ScalarAsync(
        string sql,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (string?)await command.ExecuteScalarAsync(cancellationToken);
    }

    private static async Task<List<string>> ReadStringsAsync(
        System.Data.Common.DbConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
            values.Add(reader.GetString(0));
        return values;
    }
}
