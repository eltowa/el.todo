

namespace Api.Common.Paging;

public sealed record PageRequest(int Page = 1, int PageSize = 25)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;

    public ErrorOr<PageRequest> Validate()
    {
        if (Page < 1)
        {
            return Error.Validation("validation_failed", "Page must be at least 1.");
        }

        if (PageSize is < 1 or > MaxPageSize)
        {
            return Error.Validation("validation_failed", "Page size must be between 1 and 100.");
        }

        return this;
    }
}
