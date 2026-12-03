using System.Text.Json;
using System.Text.Json.Nodes;

using Api.Common.Http;
using Api.Domain.Identity;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;

namespace Api.Infrastructure.Audit;

public sealed class AuditWriter(
    AppDbContext db,
    TimeProvider timeProvider,
    IHttpContextAccessor httpContextAccessor) : IAuditWriter
{
    public void Security(
        SecurityAuditType type,
        Guid? actorUserId,
        Guid? subjectUserId,
        object? data = null)
    {
        HttpContext? http = httpContextAccessor.HttpContext;
        DateTimeOffset now = timeProvider.GetUtcNow();
        db.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
            type.ToString(),
            now,
            actorUserId,
            subjectUserId,
            http?.Connection.RemoteIpAddress,
            CorrelationId(http),
            Serialize(data)));
    }

    public void Workspace(
        Guid workspaceId,
        WorkspaceAuditType type,
        Guid? actorUserId,
        Guid? subjectUserId,
        object? data = null)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        db.WorkspaceAuditEvents.Add(WorkspaceAuditEvent.Create(
            workspaceId,
            type.ToString(),
            now,
            actorUserId,
            subjectUserId,
            CorrelationId(httpContextAccessor.HttpContext),
            Serialize(data)));
    }

    private static string? CorrelationId(HttpContext? http)
    {
        if (http is null)
        {
            return null;
        }

        if (http.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out object? item)
            && item is string correlationId
            && !string.IsNullOrWhiteSpace(correlationId))
        {
            return correlationId;
        }

        return http.TraceIdentifier;
    }

    private static string Serialize(object? data)
    {
        if (data is null)
        {
            return "{}";
        }

        JsonNode? node = JsonSerializer.SerializeToNode(data);
        Sanitize(node);
        return node?.ToJsonString() ?? "{}";
    }

    private static void Sanitize(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (string key in obj.Select(pair => pair.Key).ToArray())
                {
                    if (IsSensitive(key))
                    {
                        obj[key] = "[redacted]";
                    }
                    else
                    {
                        Sanitize(obj[key]);
                    }
                }

                break;
            case JsonArray array:
                foreach (JsonNode? item in array)
                {
                    Sanitize(item);
                }

                break;
        }
    }

    private static bool IsSensitive(string name) =>
        name.Contains("password", StringComparison.OrdinalIgnoreCase)
        || name.Contains("token", StringComparison.OrdinalIgnoreCase)
        || name.Contains("secret", StringComparison.OrdinalIgnoreCase)
        || name.Contains("body", StringComparison.OrdinalIgnoreCase)
        || name.Contains("payload", StringComparison.OrdinalIgnoreCase)
        || name.Contains("recoverycode", StringComparison.OrdinalIgnoreCase)
        || name.Contains("comment", StringComparison.OrdinalIgnoreCase);
}
