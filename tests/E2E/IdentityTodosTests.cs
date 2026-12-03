using System.Net;
using System.Text.Json;

using Microsoft.Playwright;

using Xunit;

namespace E2E;

/// <summary>
/// API-level smoke journey: registration, email confirmation, login, current
/// user, and the personal todo create/update/complete/reopen/delete/restore
/// lifecycle against the Aspire AppHost. Ported from the Playwright TypeScript
/// spec.
/// </summary>
[Collection(E2ECollection.Name)]
public sealed class IdentityTodosTests(AppHostFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    [Fact]
    public async Task Registers_and_confirms_a_user_then_exercises_the_personal_todo_lifecycle()
    {
        string email = $"e2e-{Guid.NewGuid()}@example.test";
        const string password = "E2E-Passphrase-123";
        IAPIRequestContext request = fixture.Request;

        IAPIResponse registration = await request.PostAsync("/api/v1/auth/register", new APIRequestContextOptions
        {
            DataObject = new { email, password, displayName = "E2E User" },
        });
        await AssertStatusAsync(registration, HttpStatusCode.Created);
        using JsonDocument registrationBody = JsonDocument.Parse(await registration.TextAsync());
        Guid userId = registrationBody.RootElement.GetProperty("userId").GetGuid();

        CapturedEmail confirmation = await ReadOnlyCapturedEmailAsync(fixture.CapturePath, email);
        Assert.Equal("confirmation", confirmation.Type);
        Assert.False(string.IsNullOrWhiteSpace(confirmation.Token));

        IAPIResponse confirmed = await request.PostAsync("/api/v1/auth/confirm-email", new APIRequestContextOptions
        {
            DataObject = new { userId, token = confirmation.Token },
        });
        await AssertStatusAsync(confirmed, HttpStatusCode.NoContent);

        IAPIResponse login = await request.PostAsync("/api/v1/auth/login", new APIRequestContextOptions
        {
            DataObject = new { email, password, persistent = false },
        });
        await AssertStatusAsync(login, HttpStatusCode.OK);

        IAPIResponse currentUser = await request.GetAsync("/api/v1/me");
        await AssertStatusAsync(currentUser, HttpStatusCode.OK);
        using JsonDocument me = JsonDocument.Parse(await currentUser.TextAsync());
        Assert.Equal(email, me.RootElement.GetProperty("email").GetString());
        Assert.Equal("E2E User", me.RootElement.GetProperty("displayName").GetString());
        Assert.True(me.RootElement.GetProperty("emailConfirmed").GetBoolean());
        Assert.Equal("Active", me.RootElement.GetProperty("status").GetString());

        IAPIResponse antiforgery = await request.GetAsync("/api/v1/auth/antiforgery");
        await AssertStatusAsync(antiforgery, HttpStatusCode.OK);
        using JsonDocument antiforgeryBody = JsonDocument.Parse(await antiforgery.TextAsync());
        string token = antiforgeryBody.RootElement.GetProperty("token").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(token));

        IAPIResponse create = await request.PostAsync("/api/v1/todos", new APIRequestContextOptions
        {
            Headers = await MutationHeadersAsync(request, token),
            DataObject = new { title = "First title", description = "Created by E2E", priority = "High" },
        });
        await AssertStatusAsync(create, HttpStatusCode.Created);
        TodoResponse todo = JsonSerializer.Deserialize<TodoResponse>(await create.TextAsync(), JsonOptions)!;
        Assert.Equal("First title", todo.Title);
        Assert.Equal("Pending", todo.Status);

        IAPIResponse update = await request.PatchAsync($"/api/v1/todos/{todo.Id}", new APIRequestContextOptions
        {
            Headers = await MutationHeadersAsync(request, token, todo.Version),
            DataObject = new { title = "Updated title" },
        });
        await AssertStatusAsync(update, HttpStatusCode.OK);
        TodoResponse updated = JsonSerializer.Deserialize<TodoResponse>(await update.TextAsync(), JsonOptions)!;
        Assert.Equal("Updated title", updated.Title);

        IAPIResponse complete = await request.PostAsync($"/api/v1/todos/{todo.Id}/complete", new APIRequestContextOptions
        {
            Headers = await MutationHeadersAsync(request, token),
        });
        await AssertStatusAsync(complete, HttpStatusCode.OK);
        Assert.Equal("Completed", StatusOf(await complete.TextAsync()));

        IAPIResponse reopen = await request.PostAsync($"/api/v1/todos/{todo.Id}/reopen", new APIRequestContextOptions
        {
            Headers = await MutationHeadersAsync(request, token),
        });
        await AssertStatusAsync(reopen, HttpStatusCode.OK);
        Assert.Equal("Pending", StatusOf(await reopen.TextAsync()));

        IAPIResponse remove = await request.DeleteAsync($"/api/v1/todos/{todo.Id}", new APIRequestContextOptions
        {
            Headers = await MutationHeadersAsync(request, token),
        });
        await AssertStatusAsync(remove, HttpStatusCode.NoContent);

        IAPIResponse restore = await request.PostAsync($"/api/v1/todos/{todo.Id}/restore", new APIRequestContextOptions
        {
            Headers = await MutationHeadersAsync(request, token),
        });
        await AssertStatusAsync(restore, HttpStatusCode.OK);
        using JsonDocument restored = JsonDocument.Parse(await restore.TextAsync());
        Assert.Equal(todo.Id, restored.RootElement.GetProperty("id").GetGuid());
        Assert.Equal("Pending", restored.RootElement.GetProperty("status").GetString());
    }

    private static async Task<Dictionary<string, string>> MutationHeadersAsync(
        IAPIRequestContext request,
        string antiforgeryToken,
        int? ifMatchVersion = null)
    {
        IReadOnlyList<BrowserContextCookiesResult> cookies = await request.CookiesAsync();
        var headers = new Dictionary<string, string>
        {
            ["Cookie"] = string.Join("; ", cookies.Select(cookie => $"{cookie.Name}={cookie.Value}")),
            ["X-XSRF-TOKEN"] = antiforgeryToken,
        };
        if (ifMatchVersion is int version)
        {
            headers["If-Match"] = $"W/\"{version}\"";
        }

        return headers;
    }

    private static async Task<CapturedEmail> ReadOnlyCapturedEmailAsync(string capturePath, string email)
    {
        string content = await File.ReadAllTextAsync(capturePath, TestContext.Current.CancellationToken);
        string[] lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Single(lines);
        CapturedEmail captured = JsonSerializer.Deserialize<CapturedEmail>(lines[0], JsonOptions)!;
        Assert.Equal(email, captured.Email);
        return captured;
    }

    private static string? StatusOf(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("status").GetString();
    }

    private static async Task AssertStatusAsync(IAPIResponse response, HttpStatusCode expected)
    {
        string body = await response.TextAsync();
        Assert.True(
            response.Status == (int)expected,
            $"Expected HTTP {(int)expected} but got {response.Status}. Body: {body}");
    }

    private sealed record CapturedEmail(string Type, string Email, string Token);

    private sealed record TodoResponse(Guid Id, string Title, string Status, int Version);
}
