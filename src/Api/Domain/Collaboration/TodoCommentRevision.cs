namespace Api.Domain.Collaboration;

public sealed class TodoCommentRevision
{
    private TodoCommentRevision() { }

    public Guid Id { get; private set; }
    public Guid CommentId { get; private set; }
    public string Body { get; private set; } = default!;
    public DateTimeOffset RevisedAt { get; private set; }

    public static TodoCommentRevision Create(Guid commentId, string body, DateTimeOffset revisedAt)
    {
        if (commentId == Guid.Empty)
            throw new InvalidOperationException("validation_failed");
        if (string.IsNullOrWhiteSpace(body) || body.Length > 5000)
            throw new InvalidOperationException("validation_failed");

        return new TodoCommentRevision
        {
            Id = Guid.CreateVersion7(),
            CommentId = commentId,
            Body = body,
            RevisedAt = revisedAt
        };
    }
}
