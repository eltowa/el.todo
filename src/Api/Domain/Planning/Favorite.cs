

namespace Api.Domain.Planning;

public enum FavoriteEntityType
{
    Workspace,
    Project,
    Cycle,
    SavedView
}

/// <summary>A starred entity for the signed-in user.</summary>
public sealed class Favorite
{
    private Favorite() { }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public FavoriteEntityType EntityType { get; private set; }
    public Guid EntityId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ErrorOr<Favorite> Create(Guid userId, FavoriteEntityType entityType, Guid entityId, DateTimeOffset now)
    {
        if (userId == Guid.Empty || entityId == Guid.Empty)
        {
            return Error.Validation("validation_failed", "A user and entity are required.");
        }

        if (!Enum.IsDefined(entityType))
        {
            return Error.Validation("favorite_type_invalid", "Unknown favorite type.");
        }

        return new Favorite
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            EntityType = entityType,
            EntityId = entityId,
            CreatedAt = now
        };
    }
}
