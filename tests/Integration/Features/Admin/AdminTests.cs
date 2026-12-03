using System.Net;
using System.Net.Http.Json;

using Api.Features.Platform.Workers;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Admin;

[Collection("Postgres")]
[Trait("Category", "Admin")]
public sealed class AdminTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Standard_user_is_forbidden_from_admin_routes()
    {
        await RegisterLoginAsync("admin-standard@example.com");
        using HttpResponseMessage response = await Client.GetAsync("/api/v1/admin/users");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Platform_admin_can_read_users_and_audit()
    {
        string email = "admin-platform@example.com";
        Guid userId = await RegisterAsync(email);
        await AddRoleAsync(userId, "PlatformAdministrator");
        await LoginAsync(email);

        using HttpResponseMessage users = await Client.GetAsync("/api/v1/admin/users");
        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        Assert.Contains("admin-platform@example.com", await users.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpResponseMessage audit = await Client.GetAsync("/api/v1/admin/audit-events");
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);

        using HttpResponseMessage deliveries = await Client.GetAsync("/api/v1/admin/email-deliveries");
        Assert.Equal(HttpStatusCode.OK, deliveries.StatusCode);
    }

    [Fact]
    public async Task Retention_cleanup_purges_old_soft_deleted_todos()
    {
        await RegisterLoginAsync("retention@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = Post("/api/v1/todos", token);
        create.Content = JsonContent.Create(new { title = "Purge me", priority = "Medium" });
        using HttpResponseMessage todo = await Client.SendAsync(create);
        Guid todoId = IdOf(todo.Headers.Location!);

        using HttpRequestMessage delete = new(HttpMethod.Delete, todo.Headers.Location!);
        delete.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage deleted = await Client.SendAsync(delete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE app.todo_items SET deleted_at = now() - interval '40 days' WHERE id = {0}",
                new object[] { todoId },
                TestContext.Current.CancellationToken);
        }

        using IServiceScope scope = Factory.Services.CreateScope();
        RunRetentionCleanupService service = scope.ServiceProvider.GetRequiredService<RunRetentionCleanupService>();
        await service.RunOnceAsync(TestContext.Current.CancellationToken);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Assert.False(await db.TodoItems.IgnoreQueryFilters().AnyAsync(t => t.Id == todoId, TestContext.Current.CancellationToken));
        }
    }

    private async Task<Guid> RegisterAsync(string email)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Admin" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string token = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        return registration.UserId;
    }

    private async Task AddRoleAsync(Guid userId, string role)
    {
        using IServiceScope scope = Factory.Services.CreateScope();
        RoleManager<IdentityRole<Guid>> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(role))
            await roles.CreateAsync(new IdentityRole<Guid>(role));
        UserManager<TodoIdentityUser> users = scope.ServiceProvider.GetRequiredService<UserManager<TodoIdentityUser>>();
        TodoIdentityUser user = (await users.FindByIdAsync(userId.ToString()))!;
        await users.AddToRoleAsync(user, role);
    }

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
}
