
using Api.Domain.Notifications;
using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services.Notifications;
using Api.Services.Scheduling;

using Microsoft.EntityFrameworkCore;

namespace Api.Features.Scheduling.Workers;

public sealed class GenerateRecurringTodosService(
    AppDbContext db,
    IRecurrenceCalculator calculator,
    TimeProvider timeProvider)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Guid> ruleIds = await db.Database
            .SqlQueryRaw<Guid>(
                """
                SELECT id AS "Value" FROM app.recurrence_rules
                WHERE status = 'Active'
                  AND next_occurrence_utc <= {0}
                  AND (claimed_until IS NULL OR claimed_until < {0})
                ORDER BY next_occurrence_utc
                LIMIT 50
                FOR UPDATE SKIP LOCKED
                """,
                now)
            .ToListAsync(cancellationToken);

        int generated = 0;
        foreach (Guid ruleId in ruleIds)
        {
            RecurrenceRule? rule = await db.RecurrenceRules.FirstOrDefaultAsync(row => row.Id == ruleId, cancellationToken);
            if (rule is null) continue;

            TodoItem? template = await db.TodoItems
                .FirstOrDefaultAsync(row => row.Id == rule.TemplateTodoId, cancellationToken);
            if (template is null)
            {
                rule.End(now);
                await db.SaveChangesAsync(cancellationToken);
                continue;
            }

            int produced = 0;
            int occurrenceNumber = rule.OccurrencesGenerated;
            DateTimeOffset? next = rule.NextOccurrenceUtc;
            while (next is DateTimeOffset dueAt && dueAt <= now && produced < 10)
            {
                if (now - dueAt > TimeSpan.FromDays(30))
                {
                    db.ScheduledOccurrences.Add(ScheduledOccurrence.Create(rule.Id, occurrenceNumber, dueAt, ScheduledOccurrenceStatus.Skipped));
                }
                else
                {
                    ErrorOr<TodoItem> created = TodoItem.Create(
                        template.OwnerUserId, template.WorkspaceId, template.CategoryId,
                        template.Title, template.Description, template.Priority, template.DueAt, now);
                    if (!created.IsError)
                    {
                        TodoItem occurrence = created.Value;
                        occurrence.SetRecurrence(rule.Id, occurrenceNumber, now);
                        db.TodoItems.Add(occurrence);
                        db.ScheduledOccurrences.Add(ScheduledOccurrence.Create(rule.Id, occurrenceNumber, dueAt, ScheduledOccurrenceStatus.Generated));
                        generated++;
                    }
                }

                produced++;
                occurrenceNumber++;
                next = calculator.NextAfter(rule, dueAt.AddTicks(1), out _);
            }

            rule.RecordGenerated(occurrenceNumber - 1, next, now);
            await db.SaveChangesAsync(cancellationToken);
        }

        return generated;
    }
}

public sealed class ProcessRemindersService(
    AppDbContext db,
    INotificationWriter notify,
    TimeProvider timeProvider)
{
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Guid> reminderIds = await db.Database
            .SqlQueryRaw<Guid>(
                """
                SELECT id AS "Value" FROM app.reminders
                WHERE status = 'Scheduled'
                  AND remind_at_utc <= {0}
                  AND (claimed_until IS NULL OR claimed_until < {0})
                ORDER BY remind_at_utc
                LIMIT 100
                FOR UPDATE SKIP LOCKED
                """,
                now)
            .ToListAsync(cancellationToken);

        int sent = 0;
        foreach (Guid reminderId in reminderIds)
        {
            Reminder? reminder = await db.Reminders.FirstOrDefaultAsync(row => row.Id == reminderId, cancellationToken);
            if (reminder is null) continue;

            DateTimeOffset now2 = timeProvider.GetUtcNow();
            reminder.Claim("worker", now2.AddMinutes(2));
            await db.SaveChangesAsync(cancellationToken);

            int finalized = await db.Database.ExecuteSqlRawAsync(
                "UPDATE app.reminders SET status='Sent', processed_at={0}, updated_at={0} WHERE id={1} AND status='Processing'",
                new object[] { now2, reminderId },
                cancellationToken);
            if (finalized == 0) continue;

            await notify.NotifyAsync(new NotificationDraft(
                reminder.RecipientUserId,
                NotificationCategory.ReminderDue,
                "Reminder: {title}",
                new Dictionary<string, string> { ["title"] = reminder.TodoId.ToString() },
                $"/todos/{reminder.TodoId}",
                $"reminder:{reminder.Id}"), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            sent++;
        }

        return sent;
    }
}

public sealed class RecurrenceWorker(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<RecurrenceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<GenerateRecurringTodosService>().RunOnceAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Recurrence worker cycle failed.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), timeProvider, stoppingToken);
        }
    }
}

public sealed class ReminderWorker(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ProcessRemindersService>().RunOnceAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Reminder worker cycle failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), timeProvider, stoppingToken);
        }
    }
}
