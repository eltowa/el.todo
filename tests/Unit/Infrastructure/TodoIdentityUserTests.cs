using Api.Infrastructure.Identity;

using Xunit;

namespace Unit.Infrastructure;

public sealed class TodoIdentityUserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DisableIsIdempotentWhileDisabled()
    {
        var user = TodoIdentityUser.Create("User", Now);

        user.Disable("policy", null, Now);
        Assert.Equal("Disabled", user.Status);
        Assert.Equal(Now, user.DisabledAt);
        AssertUserCheckConstraints(user);

        user.Disable("other", Guid.CreateVersion7(), Now.AddMinutes(1));
        Assert.Equal("Disabled", user.Status);
        Assert.Equal(Now, user.DisabledAt);
        Assert.Equal("policy", user.DisabledReason);
        AssertUserCheckConstraints(user);
    }

    [Fact]
    public void DisableRejectsPendingDeletionAndDeleted()
    {
        var pendingDeletion = TodoIdentityUser.Create("User", Now);
        pendingDeletion.RequestDeletion(Now);
        Assert.Throws<InvalidOperationException>(() => pendingDeletion.Disable("policy", null, Now));
        Assert.Equal("PendingDeletion", pendingDeletion.Status);
        Assert.Null(pendingDeletion.DisabledAt);
        AssertUserCheckConstraints(pendingDeletion);

        var deleted = CreateDeletedUser();
        Assert.Throws<InvalidOperationException>(() => deleted.Disable("policy", null, Now));
        Assert.Equal("Deleted", deleted.Status);
        Assert.Null(deleted.DisabledAt);
        AssertUserCheckConstraints(deleted);
    }

    [Fact]
    public void RequestDeletionIsIdempotentWhilePendingDeletion()
    {
        var user = TodoIdentityUser.Create("User", Now);

        user.RequestDeletion(Now);
        Assert.Equal("PendingDeletion", user.Status);
        Assert.Equal(Now, user.DeletionRequestedAt);
        AssertUserCheckConstraints(user);

        user.RequestDeletion(Now.AddMinutes(1));
        Assert.Equal("PendingDeletion", user.Status);
        Assert.Equal(Now, user.DeletionRequestedAt);
        AssertUserCheckConstraints(user);
    }

    [Fact]
    public void RequestDeletionRejectsDisabledAndDeleted()
    {
        var disabled = TodoIdentityUser.Create("User", Now);
        disabled.Disable("policy", null, Now);
        Assert.Throws<InvalidOperationException>(() => disabled.RequestDeletion(Now));
        Assert.Equal("Disabled", disabled.Status);
        Assert.Null(disabled.DeletionRequestedAt);
        AssertUserCheckConstraints(disabled);

        var deleted = CreateDeletedUser();
        Assert.Throws<InvalidOperationException>(() => deleted.RequestDeletion(Now));
        Assert.Equal("Deleted", deleted.Status);
        Assert.Null(deleted.DeletionRequestedAt);
        AssertUserCheckConstraints(deleted);
    }

    // Mirrors ck_users_disabled, ck_users_deletion and ck_users_anonymized. Every
    // transition must leave the user satisfying all three.
    private static void AssertUserCheckConstraints(TodoIdentityUser user)
    {
        Assert.Equal(user.Status == "Disabled", user.DisabledAt is not null);
        Assert.True(user.Status is "PendingDeletion" or "Deleted" || user.DeletionRequestedAt is null);
        Assert.Equal(user.Status == "Deleted", user.AnonymizedAt is not null);
    }

    private static TodoIdentityUser CreateDeletedUser()
    {
        var user = TodoIdentityUser.Create("User", Now);
        SetProperty(user, nameof(TodoIdentityUser.Status), "Deleted");
        SetProperty(user, nameof(TodoIdentityUser.AnonymizedAt), (DateTimeOffset?)Now);
        return user;
    }

    private static void SetProperty(TodoIdentityUser user, string propertyName, object? value) =>
        typeof(TodoIdentityUser).GetProperty(propertyName)!
            .SetValue(user, value);
}
