using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services.Scheduling;

using Microsoft.EntityFrameworkCore;

namespace Api.Infrastructure.Scheduling;

public sealed class ReminderScheduler(AppDbContext db, TimeProvider timeProvider) : IReminderScheduler
{
    public async Task OnTodoDueChangedAsync(TodoItem todo, CancellationToken ct)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Reminder> reminders = await db.Reminders
            .Where(reminder => reminder.TodoId == todo.Id
                && reminder.Kind == ReminderKind.BeforeDue
                && reminder.Status == ReminderStatus.Scheduled)
            .ToListAsync(ct);

        foreach (Reminder reminder in reminders)
        {
            if (todo.DueAt is null || reminder.OffsetMinutes is null)
            {
                reminder.Cancel(now);
                continue;
            }

            DateTimeOffset remindAt = todo.DueAt.Value.AddMinutes(-reminder.OffsetMinutes.Value);
            if (remindAt == reminder.RemindAtUtc)
            {
                continue;
            }

            if (remindAt <= now)
            {
                reminder.Cancel(now);
                continue;
            }

            reminder.Cancel(now);
            var replacement = Reminder.CreateBeforeDue(
                todo.Id,
                todo.WorkspaceId,
                reminder.RecipientUserId,
                reminder.CreatedByUserId,
                todo.DueAt.Value,
                reminder.OffsetMinutes.Value,
                now);

            if (!replacement.IsError)
            {
                db.Reminders.Add(replacement.Value);
            }
        }
    }

    public async Task SkipForTodoAsync(Guid todoId, string reason, CancellationToken ct)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Reminder> reminders = await ActiveReminders(todoId)
            .ToListAsync(ct);

        foreach (Reminder reminder in reminders)
        {
            SetStatus(reminder, ReminderStatus.Skipped, now);
        }
    }

    public async Task ReinstateForTodoAsync(Guid todoId, CancellationToken ct)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Reminder> reminders = await db.Reminders
            .Where(reminder => reminder.TodoId == todoId
                && reminder.Status == ReminderStatus.Skipped)
            .ToListAsync(ct);

        foreach (Reminder reminder in reminders)
        {
            SetStatus(reminder, ReminderStatus.Scheduled, now);
        }
    }

    public async Task CancelForMemberAsync(Guid workspaceId, Guid userId, CancellationToken ct)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<Reminder> reminders = await db.Reminders
            .Where(reminder => reminder.WorkspaceId == workspaceId
                && reminder.RecipientUserId == userId
                && (reminder.Status == ReminderStatus.Scheduled
                    || reminder.Status == ReminderStatus.Processing))
            .ToListAsync(ct);

        foreach (Reminder reminder in reminders)
        {
            reminder.Cancel(now);
        }
    }

    private IQueryable<Reminder> ActiveReminders(Guid todoId) =>
        db.Reminders.Where(reminder => reminder.TodoId == todoId
            && (reminder.Status == ReminderStatus.Scheduled
                || reminder.Status == ReminderStatus.Processing));

    private void SetStatus(Reminder reminder, ReminderStatus status, DateTimeOffset now)
    {
        db.Entry(reminder).Property(entity => entity.Status).CurrentValue = status;
        db.Entry(reminder).Property(entity => entity.UpdatedAt).CurrentValue = now;
    }
}
