using Api.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace Api.Features.Platform.Workers;

public sealed class RunRetentionCleanupService(AppDbContext db, IConfiguration configuration, TimeProvider timeProvider)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateTimeOffset todoCutoff = now.AddDays(-30);
        int purged = 0;

        purged += await db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM app.subtasks WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0});
            DELETE FROM app.todo_tags WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0});
            DELETE FROM app.todo_assignees WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0});
            DELETE FROM app.todo_comment_revisions WHERE comment_id IN (SELECT id FROM app.todo_comments WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0}));
            DELETE FROM app.todo_comments WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0});
            DELETE FROM app.todo_watchers WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0});
            DELETE FROM app.todo_activities WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0});
            DELETE FROM app.reminders WHERE todo_id IN (SELECT id FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0});
            DELETE FROM app.todo_items WHERE deleted_at IS NOT NULL AND deleted_at < {0};
            """,
            new object[] { todoCutoff }, cancellationToken);

        purged += await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM app.user_sessions WHERE (revoked_at IS NOT NULL OR expires_at < {0}) AND created_at < {1}",
            new object[] { now, now.AddDays(-30) }, cancellationToken);

        int auditDays = configuration.GetValue("Retention:AuditDays", 365);
        purged += await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM app.security_audit_events WHERE occurred_at < {0}",
            new object[] { now.AddDays(-auditDays) }, cancellationToken);

        int emailDays = configuration.GetValue("Retention:EmailDeliveryDays", 30);
        purged += await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM app.email_deliveries WHERE status IN ('Sent','Failed') AND completed_at IS NOT NULL AND completed_at < {0}",
            new object[] { now.AddDays(-emailDays) }, cancellationToken);

        int notificationDays = configuration.GetValue("Retention:NotificationDays", 365);
        purged += await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM app.notifications WHERE is_read = true AND created_at < {0}",
            new object[] { now.AddDays(-notificationDays) }, cancellationToken);

        purged += await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM app.idempotency_keys WHERE created_at < {0}",
            new object[] { now.AddHours(-24) }, cancellationToken);

        return purged;
    }
}

public sealed class RetentionWorker(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<RunRetentionCleanupService>().RunOnceAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Retention worker cycle failed.");
            }

            await Task.Delay(TimeSpan.FromHours(24), timeProvider, stoppingToken);
        }
    }
}
