using Api.Common.Http;

using Api.Domain.Planning;
using Api.Features.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Planning.Favorites;

public sealed record FavoriteResponse(Guid Id, string EntityType, Guid EntityId, DateTimeOffset CreatedAt);

public static class ListFavorites
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/favorites", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                FavoriteResponse[] items = await db.Favorites.AsNoTracking()
                    .Where(favorite => favorite.UserId == userId)
                    .OrderBy(favorite => favorite.CreatedAt)
                    .Select(favorite => new FavoriteResponse(favorite.Id, favorite.EntityType.ToString(), favorite.EntityId, favorite.CreatedAt))
                    .ToArrayAsync(http.RequestAborted);
                return Results.Ok(items);
            }).RequireAuthorization();
        }
    }
}

public static class AddFavorite
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPut("/api/v1/favorites/{type}/{entityId:guid}", async (
                string type,
                Guid entityId,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                if (!Enum.TryParse(type, ignoreCase: true, out FavoriteEntityType entityType))
                {
                    return Results.Json(Error.Validation("favorite_type_invalid", "Unknown favorite type.").ToProblemDetails(http), statusCode: 400);
                }

                Favorite? existing = await db.Favorites.FirstOrDefaultAsync(
                    favorite => favorite.UserId == userId && favorite.EntityType == entityType && favorite.EntityId == entityId,
                    cancellationToken);
                if (existing is not null)
                {
                    return Results.Ok(new FavoriteResponse(existing.Id, existing.EntityType.ToString(), existing.EntityId, existing.CreatedAt));
                }

                ErrorOr<Favorite> created = Favorite.Create(userId, entityType, entityId, timeProvider.GetUtcNow());
                if (created.IsError)
                {
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                }

                db.Favorites.Add(created.Value);
                await db.SaveChangesAsync(cancellationToken);
                Favorite favorite = created.Value;
                return Results.Created($"/api/v1/favorites/{favorite.EntityType}/{favorite.EntityId}", new FavoriteResponse(favorite.Id, favorite.EntityType.ToString(), favorite.EntityId, favorite.CreatedAt));
            }).RequireAuthorization();
        }
    }
}

public static class RemoveFavorite
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/favorites/{type}/{entityId:guid}", async (
                string type,
                Guid entityId,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                if (!Enum.TryParse(type, ignoreCase: true, out FavoriteEntityType entityType))
                {
                    return Results.Json(Error.Validation("favorite_type_invalid", "Unknown favorite type.").ToProblemDetails(http), statusCode: 400);
                }

                Favorite? favorite = await db.Favorites.FirstOrDefaultAsync(
                    row => row.UserId == userId && row.EntityType == entityType && row.EntityId == entityId, cancellationToken);
                if (favorite is null) return Results.NoContent();

                db.Favorites.Remove(favorite);
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
