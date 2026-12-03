

namespace Api.Domain.Workspaces;

public sealed class WorkspaceInvitation
{
    private WorkspaceInvitation() { }

    public Guid Id { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string EmailNormalized { get; private set; } = default!;
    public WorkspaceRole Role { get; private set; }
    public byte[] TokenHash { get; private set; } = Array.Empty<byte>();
    public InvitationStatus Status { get; private set; }
    public Guid InvitedByUserId { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public Guid? AcceptedByUserId { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ErrorOr<WorkspaceInvitation> Create(
        Guid workspaceId,
        string? email,
        WorkspaceRole role,
        byte[] tokenHash,
        DateTimeOffset expiresAt,
        Guid invitedByUserId,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty || invitedByUserId == Guid.Empty)
            return
                Error.Validation("validation_failed", "Workspace and inviter are required.");

        if (role == WorkspaceRole.Owner)
            return
                Error.Validation("invalid_role", "Owner cannot be invited.");

        var normalizedEmail = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalizedEmail) || normalizedEmail.Length is < 3 or > 254)
            return
                Error.Validation("validation_failed", "Email must contain 3 to 254 characters.");

        if (tokenHash is null || tokenHash.Length == 0)
            return
                Error.Validation("validation_failed", "A token hash is required.");

        if (expiresAt <= now)
            return
                Error.Validation("validation_failed", "Invitation expiry must be in the future.");

        return new WorkspaceInvitation
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspaceId,
            EmailNormalized = normalizedEmail,
            Role = role,
            TokenHash = tokenHash,
            Status = InvitationStatus.Pending,
            InvitedByUserId = invitedByUserId,
            ExpiresAt = expiresAt,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool Accept(Guid userId, DateTimeOffset now)
    {
        if (Status == InvitationStatus.Accepted) return false;
        if (Status == InvitationStatus.Expired ||
            (Status == InvitationStatus.Pending && now >= ExpiresAt))
            throw new InvalidOperationException("invitation_expired");
        if (Status != InvitationStatus.Pending)
            throw new InvalidOperationException("invitation_unavailable");
        if (userId == Guid.Empty) throw new InvalidOperationException("validation_failed");

        Status = InvitationStatus.Accepted;
        AcceptedByUserId = userId;
        AcceptedAt = now;
        ResolvedAt = now;
        UpdatedAt = now;
        return true;
    }

    public bool Reject(DateTimeOffset now) => Resolve(InvitationStatus.Rejected, now);

    public bool Cancel(DateTimeOffset now) => Resolve(InvitationStatus.Cancelled, now);

    public bool Expire(DateTimeOffset now) => Resolve(InvitationStatus.Expired, now);

    public bool Resend(byte[] tokenHash, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (Status != InvitationStatus.Pending)
            throw new InvalidOperationException("not_pending");
        if (now >= ExpiresAt)
            throw new InvalidOperationException("invitation_expired");
        if (tokenHash is null || tokenHash.Length == 0)
            throw new InvalidOperationException("validation_failed");
        if (expiresAt <= now)
            throw new InvalidOperationException("validation_failed");

        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        UpdatedAt = now;
        return true;
    }

    private bool Resolve(InvitationStatus status, DateTimeOffset now)
    {
        if (Status == status) return false;
        if (Status != InvitationStatus.Pending)
            throw new InvalidOperationException("invitation_unavailable");

        Status = status;
        ResolvedAt = now;
        UpdatedAt = now;
        return true;
    }
}
