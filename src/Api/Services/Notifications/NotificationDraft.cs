using Api.Domain.Notifications;

namespace Api.Services.Notifications;

public sealed record NotificationDraft(
    Guid RecipientUserId,
    NotificationCategory Category,
    string TextKey,
    IReadOnlyDictionary<string, string> Args,
    string? LinkPath,
    string SourceKey);
