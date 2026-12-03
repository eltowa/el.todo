using Microsoft.AspNetCore.Identity;

namespace Api.Infrastructure.Identity;

public sealed class TodoIdentityUser : IdentityUser<Guid>
{
    public string DisplayName { get; private set; } = "User";
    public string? AvatarUrl { get; private set; }
    public string TimeZoneId { get; private set; } = "UTC";
    public string Locale { get; private set; } = "en";
    public string Status { get; private set; } = "Active";
    public DateTimeOffset? DisabledAt { get; private set; }
    public string? DisabledReason { get; private set; }
    public Guid? DisabledByUserId { get; private set; }
    public DateTimeOffset? DeletionRequestedAt { get; private set; }
    public DateTimeOffset? AnonymizedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static TodoIdentityUser Create(string displayName, DateTimeOffset now) =>
        new()
        {
            DisplayName = displayName,
            CreatedAt = now,
            UpdatedAt = now
        };

    public void UpdateProfile(string displayName, string? avatarUrl, string timeZoneId, string locale, DateTimeOffset now)
    {
        DisplayName = displayName;
        AvatarUrl = avatarUrl;
        TimeZoneId = timeZoneId;
        Locale = locale;
        UpdatedAt = now;
    }

    public void Disable(string reason, Guid? disabledByUserId, DateTimeOffset now)
    {
        if (Status == "Disabled") return;
        if (Status != "Active") throw new InvalidOperationException("invalid_state_transition");

        Status = "Disabled";
        DisabledAt = now;
        DisabledReason = reason;
        DisabledByUserId = disabledByUserId;
        UpdatedAt = now;
    }

    public void RequestDeletion(DateTimeOffset now)
    {
        if (Status == "PendingDeletion") return;
        if (Status != "Active") throw new InvalidOperationException("invalid_state_transition");

        Status = "PendingDeletion";
        DeletionRequestedAt = now;
        UpdatedAt = now;
    }

    public bool Reactivate(DateTimeOffset now)
    {
        if (Status != "Disabled") return false;
        Status = "Active";
        DisabledAt = null;
        DisabledReason = null;
        DisabledByUserId = null;
        UpdatedAt = now;
        return true;
    }

    public bool CancelDeletion(DateTimeOffset now)
    {
        if (Status != "PendingDeletion") return false;

        Status = "Active";
        DeletionRequestedAt = null;
        UpdatedAt = now;
        return true;
    }
}
