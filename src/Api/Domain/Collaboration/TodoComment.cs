

namespace Api.Domain.Collaboration;

public sealed class TodoComment
{
    private TodoComment() { }

    public Guid Id { get; private set; }
    public Guid TodoId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid AuthorUserId { get; private set; }
    public string Body { get; private set; } = default!;
    public Guid[] MentionedUserIds { get; private set; } = Array.Empty<Guid>();
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? EditedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public Guid? DeletedByUserId { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<TodoComment> Create(
        Guid todoId,
        Guid workspaceId,
        Guid authorUserId,
        string? body,
        IEnumerable<Guid>? mentionedUserIds,
        DateTimeOffset now)
    {
        if (todoId == Guid.Empty || workspaceId == Guid.Empty || authorUserId == Guid.Empty)
            return
                Error.Validation("validation_failed", "Todo, workspace and author are required.");

        if (!TryNormalizeBody(body, out var normalizedBody, out var bodyError))
            return bodyError!.Value;

        if (!TryNormalizeMentions(mentionedUserIds, out var mentions))
            return
                Error.Validation("invalid_mention", "Mentions must be distinct, valid user ids and at most 20.");

        return new TodoComment
        {
            Id = Guid.CreateVersion7(),
            TodoId = todoId,
            WorkspaceId = workspaceId,
            AuthorUserId = authorUserId,
            Body = normalizedBody,
            MentionedUserIds = mentions,
            CreatedAt = now
        };
    }

    public bool Edit(string? body, IEnumerable<Guid>? mentionedUserIds, DateTimeOffset now)
    {
        if (DeletedAt is not null) throw new InvalidOperationException("not_found");
        if (!TryNormalizeBody(body, out var normalizedBody, out _))
            throw new InvalidOperationException("validation_failed");
        if (!TryNormalizeMentions(mentionedUserIds, out var mentions))
            throw new InvalidOperationException("invalid_mention");

        if (Body == normalizedBody && MentionedUserIds.SequenceEqual(mentions)) return false;

        Body = normalizedBody;
        MentionedUserIds = mentions;
        EditedAt = now;
        return true;
    }

    public bool SoftDelete(Guid userId, DateTimeOffset now)
    {
        if (DeletedAt is not null) return false;
        if (userId == Guid.Empty) throw new InvalidOperationException("validation_failed");
        DeletedAt = now;
        DeletedByUserId = userId;
        return true;
    }

    private static bool TryNormalizeBody(string? body, out string normalized, out Error? error)
    {
        normalized = body?.Trim() ?? string.Empty;
        if (normalized.Length is < 1 or > 5000)
        {
            error = Error.Validation("validation_failed", "Body must contain 1 to 5,000 characters.");
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryNormalizeMentions(IEnumerable<Guid>? mentionedUserIds, out Guid[] mentions)
    {
        mentions = (mentionedUserIds ?? Array.Empty<Guid>()).Distinct().ToArray();
        return mentions.Length <= 20 && mentions.All(id => id != Guid.Empty);
    }
}
