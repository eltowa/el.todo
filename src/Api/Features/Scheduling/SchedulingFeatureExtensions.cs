using Api.Common.Time;
using Api.Infrastructure.Scheduling;
using Api.Services.Scheduling;

namespace Api.Features.Scheduling;

/// <summary>
/// Registers recurrence/reminder services and the time-driven workers next to
/// their implementations.
/// </summary>
public static class SchedulingFeatureExtensions
{
    public static IHostApplicationBuilder AddSchedulingFeature(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<IReminderScheduler, ReminderScheduler>();
        builder.Services.AddScoped<IRecurrenceCalculator, RecurrenceCalculator>();
        builder.Services.AddSingleton<IClockZoneResolver, NodaTimeClockZoneResolver>();
        builder.Services.AddScoped<Workers.GenerateRecurringTodosService>();
        builder.Services.AddScoped<Workers.ProcessRemindersService>();
        if (!builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddHostedService<Workers.RecurrenceWorker>();
            builder.Services.AddHostedService<Workers.ReminderWorker>();
        }

        return builder;
    }
}
