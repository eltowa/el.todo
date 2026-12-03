using Api.Domain.Notifications;
using Api.Infrastructure.Persistence;
using Api.Services.Notifications;

using Microsoft.EntityFrameworkCore;

namespace Api.Features.Notifications.Workers;

public sealed class ProcessEmailQueueService(
    AppDbContext db,
    IEmailProvider provider,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan[] Backoff =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(3),
        TimeSpan.FromHours(6)
    ];

    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Guid> ids = await db.Database
            .SqlQueryRaw<Guid>(
                """
                SELECT id AS "Value" FROM app.email_deliveries
                WHERE status IN ('Queued','RetryScheduled')
                  AND next_attempt_at <= {0}
                  AND (claimed_until IS NULL OR claimed_until < {0})
                ORDER BY next_attempt_at
                LIMIT 20
                FOR UPDATE SKIP LOCKED
                """,
                now)
            .ToListAsync(cancellationToken);

        int processed = 0;
        foreach (Guid id in ids)
        {
            EmailDelivery? delivery = await db.EmailDeliveries.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
            if (delivery is null) continue;

            delivery.Claim("worker", now.AddMinutes(2));
            await db.SaveChangesAsync(cancellationToken);

            var message = new EmailMessage(
                delivery.NotificationId,
                delivery.RecipientUserId,
                delivery.ToAddress,
                delivery.TemplateKey,
                delivery.Locale,
                delivery.Subject,
                delivery.ProtectedPayload);

            try
            {
                string? providerMessageId = await provider.SendAsync(message, delivery.Id.ToString(), cancellationToken);
                delivery.MarkSent(providerMessageId, timeProvider.GetUtcNow());
            }
            catch (Exception)
            {
                if (delivery.AttemptCount >= Backoff.Length)
                    delivery.MarkFailed("provider_error", timeProvider.GetUtcNow());
                else
                    delivery.ScheduleRetry(timeProvider.GetUtcNow().Add(Backoff[delivery.AttemptCount]), "provider_error", timeProvider.GetUtcNow());
            }

            await db.SaveChangesAsync(cancellationToken);
            processed++;
        }

        return processed;
    }
}

public sealed class ExpireInvitationsService(AppDbContext db, TimeProvider timeProvider)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        return await db.Database.ExecuteSqlRawAsync(
            "UPDATE app.workspace_invitations SET status='Expired', resolved_at={0}, updated_at={0} WHERE status='Pending' AND expires_at <= {0}",
            new object[] { now },
            cancellationToken);
    }
}

public sealed class EmailQueueWorker(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<EmailQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
                ProcessEmailQueueService service = scope.ServiceProvider.GetRequiredService<ProcessEmailQueueService>();
                await service.RunOnceAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Email queue worker cycle failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), timeProvider, stoppingToken);
        }
    }
}

public sealed class InvitationExpiryWorker(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<InvitationExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
                ExpireInvitationsService service = scope.ServiceProvider.GetRequiredService<ExpireInvitationsService>();
                await service.RunOnceAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Invitation expiry worker cycle failed.");
            }

            await Task.Delay(TimeSpan.FromMinutes(15), timeProvider, stoppingToken);
        }
    }
}
