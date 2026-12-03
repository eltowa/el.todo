using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Security;

/// <summary>
/// Sends every state-changing endpoint without the antiforgery header so the
/// handler's CSRF guard branch is exercised for each slice.
/// </summary>
[Collection("Postgres")]
[Trait("Category", "Csrf")]
public sealed class AntiforgeryCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    private static readonly string T = Guid.Empty.ToString();

    public static TheoryData<string, string> Mutations()
    {
        var data = new TheoryData<string, string>
        {
            { "POST", "/api/v1/workspaces" },
            { "PATCH", $"/api/v1/workspaces/{T}" },
            { "POST", $"/api/v1/workspaces/{T}/archive" },
            { "DELETE", $"/api/v1/workspaces/{T}" },
            { "POST", $"/api/v1/workspaces/{T}/transfer-ownership" },
            { "POST", $"/api/v1/workspaces/{T}/leave" },
            { "POST", $"/api/v1/workspaces/{T}/invitations" },
            { "DELETE", $"/api/v1/workspaces/{T}/invitations/{T}" },
            { "POST", $"/api/v1/workspaces/{T}/invitations/{T}/resend" },
            { "POST", $"/api/v1/workspaces/{T}/projects" },
            { "PATCH", $"/api/v1/workspaces/{T}/projects/{T}" },
            { "DELETE", $"/api/v1/workspaces/{T}/projects/{T}" },
            { "POST", $"/api/v1/workspaces/{T}/projects/{T}/milestones" },
            { "PATCH", $"/api/v1/workspaces/{T}/projects/{T}/milestones/{T}" },
            { "DELETE", $"/api/v1/workspaces/{T}/projects/{T}/milestones/{T}" },
            { "POST", $"/api/v1/workspaces/{T}/cycles" },
            { "PATCH", $"/api/v1/workspaces/{T}/cycles/{T}" },
            { "DELETE", $"/api/v1/workspaces/{T}/cycles/{T}" },
            { "POST", $"/api/v1/workspaces/{T}/roles" },
            { "PATCH", $"/api/v1/workspaces/{T}/roles/{T}" },
            { "DELETE", $"/api/v1/workspaces/{T}/roles/{T}" },
            { "PUT", $"/api/v1/workspaces/{T}/members/{T}/role" },
            { "PUT", $"/api/v1/workspaces/{T}/members/{T}/grants" },
            { "POST", "/api/v1/todos" },
            { "PATCH", $"/api/v1/todos/{T}" },
            { "DELETE", $"/api/v1/todos/{T}" },
            { "POST", $"/api/v1/todos/{T}/complete" },
            { "POST", $"/api/v1/todos/{T}/reopen" },
            { "POST", $"/api/v1/todos/{T}/archive" },
            { "POST", $"/api/v1/todos/{T}/unarchive" },
            { "POST", $"/api/v1/todos/{T}/restore" },
            { "POST", "/api/v1/todos/bulk" },
            { "POST", $"/api/v1/todos/{T}/subtasks" },
            { "PATCH", $"/api/v1/todos/{T}/subtasks/{T}" },
            { "DELETE", $"/api/v1/todos/{T}/subtasks/{T}" },
            { "PUT", $"/api/v1/todos/{T}/subtasks/order" },
            { "POST", $"/api/v1/todos/{T}/comments" },
            { "PATCH", $"/api/v1/todos/{T}/comments/{T}" },
            { "DELETE", $"/api/v1/todos/{T}/comments/{T}" },
            { "POST", $"/api/v1/todos/{T}/reminders" },
            { "PATCH", $"/api/v1/todos/{T}/reminders/{T}" },
            { "DELETE", $"/api/v1/todos/{T}/reminders/{T}" },
            { "POST", $"/api/v1/todos/{T}/recurrence" },
            { "PATCH", $"/api/v1/todos/{T}/recurrence" },
            { "POST", $"/api/v1/todos/{T}/recurrence/stop" },
            { "POST", $"/api/v1/todos/{T}/relations" },
            { "DELETE", $"/api/v1/todos/{T}/relations/{T}" },
            { "PATCH", $"/api/v1/todos/{T}/planning" },
            { "POST", $"/api/v1/todos/{T}/assignees" },
            { "DELETE", $"/api/v1/todos/{T}/assignees/{T}" },
            { "PUT", $"/api/v1/todos/{T}/tags/{T}" },
            { "DELETE", $"/api/v1/todos/{T}/tags/{T}" },
            { "POST", "/api/v1/categories" },
            { "PATCH", $"/api/v1/categories/{T}" },
            { "DELETE", $"/api/v1/categories/{T}" },
            { "POST", "/api/v1/tags" },
            { "PATCH", $"/api/v1/tags/{T}" },
            { "DELETE", $"/api/v1/tags/{T}" },
            { "POST", "/api/v1/saved-views" },
            { "PATCH", $"/api/v1/saved-views/{T}" },
            { "DELETE", $"/api/v1/saved-views/{T}" },
            { "PUT", $"/api/v1/favorites/Project/{T}" },
            { "DELETE", $"/api/v1/favorites/Project/{T}" },
            { "PUT", "/api/v1/notifications/preferences" },
            { "POST", "/api/v1/notifications/read-all" },
            { "POST", $"/api/v1/notifications/{T}/read" },
            { "POST", "/api/v1/me/mfa/setup" },
            { "POST", "/api/v1/me/mfa/enable" },
            { "POST", "/api/v1/me/mfa/recovery-codes" },
            { "DELETE", "/api/v1/me/mfa" },
            { "DELETE", $"/api/v1/me/sessions/{T}" },
        };
        return data;
    }

    [Theory]
    [MemberData(nameof(Mutations))]
    public async Task Mutation_without_antiforgery_header_is_rejected(string method, string path)
    {
        await RegisterLoginAsync("csrf@example.com");

        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method is "POST" or "PUT" or "PATCH" or "DELETE")
        {
            request.Content = JsonContent.Create(new { name = "x", title = "x", body = "x", password = "x", code = "x", email = "x", role = "Member", kind = "Absolute", confirmName = "x" });
        }

        using HttpResponseMessage response = await Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
