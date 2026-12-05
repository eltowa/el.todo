using Api.Common.Http;
using Api.Infrastructure.Persistence;

using Carter;

using Microsoft.EntityFrameworkCore;

using Scalar.AspNetCore;

using ServiceDefaults;

namespace Api.Configurations;

/// <summary>
/// Request pipeline and endpoint mapping. Startup work that must run before the
/// server accepts requests (E2E migration, Development OpenAPI/Scalar) is here too.
/// </summary>
public static class PipelineExtensions
{
    public static async Task PrepareApiAsync(this WebApplication app)
    {
        if (app.Environment.IsEnvironment("E2E"))
        {
            await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
        }

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.MapScalarApiReference();
        }
    }

    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        // Outermost guard: unhandled exceptions become generic problem details.
        app.UseExceptionHandler();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<CorrelationIdMiddleware>();
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseAuthentication();
        app.UseMiddleware<Api.Infrastructure.Security.PermissionClaimsMiddleware>();
        app.UseAuthorization();
        app.UseRateLimiter();
        return app;
    }

    public static WebApplication MapApiEndpoints(this WebApplication app)
    {
        app.MapDefaultEndpoints();
        app.MapCarter();

        // The remaining feature maps share one versioned route builder per area.
        Api.Features.Identity.Mfa.MfaEndpoints.MapMfa(app.NewVersionedApi("Identity"));
        Api.Features.Todos.Subtasks.Subtasks.MapSubtasks(app.NewVersionedApi("Todos"));
        Api.Features.Identity.External.ExternalAuthEndpoints.MapExternalAuth(app.NewVersionedApi("Identity"));
        Api.Features.Scheduling.Recurrence.Recurrence.MapRecurrence(app.NewVersionedApi("Scheduling"));
        Api.Features.Scheduling.Reminders.Reminders.MapReminders(app.NewVersionedApi("Scheduling"));
        Api.Features.Reporting.Reporting.MapReporting(app.NewVersionedApi("Reporting"));
        Api.Features.Admin.AdminUsers.MapAdmin(app.NewVersionedApi("Admin"));
        return app;
    }
}
