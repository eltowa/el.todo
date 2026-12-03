using System.Text.RegularExpressions;



namespace Api.Domain.Organization;

public sealed class Category
{
    private static readonly Regex ColorPattern = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    private Category() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = default!;
    public OrganizationScope Scope { get; private set; }
    public Guid? OwnerUserId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public string? Color { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public uint Version { get; private set; }

    public static ErrorOr<Category> CreatePersonal(
        Guid ownerUserId,
        string? name,
        string? color,
        DateTimeOffset now)
    {
        if (ownerUserId == Guid.Empty)
            return Invalid("A category owner is required.");

        return CreateInternal(OrganizationScope.Personal, ownerUserId, null, name, color, now);
    }

    public static ErrorOr<Category> CreateWorkspace(
        Guid workspaceId,
        string? name,
        string? color,
        DateTimeOffset now)
    {
        if (workspaceId == Guid.Empty)
            return Invalid("A workspace is required.");

        return CreateInternal(OrganizationScope.Workspace, null, workspaceId, name, color, now);
    }

    public bool Update(string? name, string? color, DateTimeOffset now)
    {
        if (DeletedAt is not null) throw new InvalidOperationException("not_found");

        var trimmedName = ValidateName(name);
        var normalizedColor = ValidateColor(color);
        if (Name == trimmedName && Color == normalizedColor)
            return false;

        Name = trimmedName;
        Color = normalizedColor;
        UpdatedAt = now;
        return true;
    }

    public bool SoftDelete(DateTimeOffset now)
    {
        if (DeletedAt is not null) return false;
        DeletedAt = now;
        UpdatedAt = now;
        return true;
    }

    private static ErrorOr<Category> CreateInternal(
        OrganizationScope scope,
        Guid? ownerUserId,
        Guid? workspaceId,
        string? name,
        string? color,
        DateTimeOffset now)
    {
        string trimmedName;
        string? normalizedColor;
        try
        {
            trimmedName = ValidateName(name);
            normalizedColor = ValidateColor(color);
        }
        catch (InvalidOperationException exception)
        {
            return Invalid(exception.Message);
        }

        return new Category
        {
            Id = Guid.CreateVersion7(),
            Name = trimmedName,
            Scope = scope,
            OwnerUserId = ownerUserId,
            WorkspaceId = workspaceId,
            Color = normalizedColor,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private static string ValidateName(string? name)
    {
        var trimmedName = name?.Trim();
        if (string.IsNullOrEmpty(trimmedName) || trimmedName.Length > 50)
            throw new InvalidOperationException("Name must contain 1 to 50 characters.");
        return trimmedName;
    }

    private static string? ValidateColor(string? color)
    {
        if (color is null) return null;
        var trimmedColor = color.Trim();
        if (!ColorPattern.IsMatch(trimmedColor))
            throw new InvalidOperationException("Color must use the #RRGGBB format.");
        return trimmedColor;
    }

    private static Error Invalid(string detail) => Error.Validation("validation_failed", detail);
}
