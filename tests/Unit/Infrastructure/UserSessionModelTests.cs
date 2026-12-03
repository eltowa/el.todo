using Api.Domain.Collaboration;
using Api.Infrastructure.Identity;
using Api.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Unit.Infrastructure;

public sealed class UserSessionModelTests
{
    [Fact]
    public void IpAddressUsesPostgreSqlInetColumn()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=todo;Username=postgres;Password=postgres")
            .UseSnakeCaseNamingConvention()
            .Options;

        using var db = new AppDbContext(options);
        var property = db.Model.FindEntityType(typeof(UserSession))!
            .FindProperty(nameof(UserSession.IpAddress))!;

        Assert.Equal("inet", property.GetColumnType());
    }

    [Fact]
    public void TodoCommentUsesXminConcurrencyToken()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=todo;Username=postgres;Password=postgres")
            .UseSnakeCaseNamingConvention()
            .Options;

        using var db = new AppDbContext(options);
        var property = db.Model.FindEntityType(typeof(TodoComment))!
            .FindProperty(nameof(TodoComment.Version))!;

        Assert.True(property.IsConcurrencyToken);
        Assert.Equal("xid", property.GetColumnType());
        Assert.Equal("xmin", property.GetColumnName());
    }

    [Fact]
    public void PersistenceEntitiesDoNotExposePublicSettersForTheirOwnState()
    {
        AssertNoPublicSetters(typeof(TodoIdentityUser),
            nameof(TodoIdentityUser.DisplayName),
            nameof(TodoIdentityUser.AvatarUrl),
            nameof(TodoIdentityUser.TimeZoneId),
            nameof(TodoIdentityUser.Locale),
            nameof(TodoIdentityUser.Status),
            nameof(TodoIdentityUser.DisabledAt),
            nameof(TodoIdentityUser.DisabledReason),
            nameof(TodoIdentityUser.DisabledByUserId),
            nameof(TodoIdentityUser.DeletionRequestedAt),
            nameof(TodoIdentityUser.CreatedAt),
            nameof(TodoIdentityUser.UpdatedAt));
        AssertNoPublicSetters(typeof(UserSession),
            nameof(UserSession.Id),
            nameof(UserSession.UserId),
            nameof(UserSession.User),
            nameof(UserSession.SecurityStamp),
            nameof(UserSession.CreatedAt),
            nameof(UserSession.LastSeenAt),
            nameof(UserSession.ExpiresAt),
            nameof(UserSession.RevokedAt),
            nameof(UserSession.RevokedReason),
            nameof(UserSession.IpAddress),
            nameof(UserSession.UserAgent),
            nameof(UserSession.IsPersistent));
    }

    private static void AssertNoPublicSetters(Type type, params string[] propertyNames)
    {
        foreach (var name in propertyNames)
        {
            var setter = type.GetProperty(name)!.SetMethod;
            Assert.True(setter is null || !setter.IsPublic, $"{type.Name}.{name} has a public setter.");
        }
    }
}
