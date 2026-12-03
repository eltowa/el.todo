using ErrorOr;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Api.Common.Http;

public static class ProblemDetailsExtensions
{
    public static int ToStatusCode(this Error error) =>
        error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => error.NumericType is >= 400 and <= 599
                ? error.NumericType
                : StatusCodes.Status500InternalServerError
        };

    public static ProblemDetails ToProblemDetails(this Error error, string correlationId)
    {
        var problem = new ProblemDetails
        {
            Status = error.ToStatusCode(),
            Title = GetTitle(error.Type),
            Detail = error.Description,
            Type = $"https://httpstatuses.com/{error.ToStatusCode()}"
        };

        problem.Extensions["code"] = error.Code;
        problem.Extensions["correlationId"] = correlationId;
        return problem;
    }

    public static ProblemDetails ToProblemDetails(this Error error, HttpContext httpContext) =>
        error.ToProblemDetails(GetCorrelationId(httpContext));

    /// <summary>
    /// Builds a <see cref="ValidationProblemDetails"/> that carries every property
    /// error, so FluentValidation can report multiple fields at once.
    /// </summary>
    public static ProblemDetails ToProblemDetails(this IReadOnlyList<Error> errors, HttpContext httpContext)
    {
        if (errors.Count == 0)
        {
            return Error.Unexpected("unexpected", "An unexpected error occurred.").ToProblemDetails(httpContext);
        }

        if (errors.Count == 1)
        {
            return errors[0].ToProblemDetails(httpContext);
        }

        Dictionary<string, string[]> fieldErrors = errors
            .Where(error => error.Type == ErrorType.Validation)
            .GroupBy(error => error.Code)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());

        var problem = new ValidationProblemDetails(fieldErrors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Validation failed",
            Detail = "One or more fields are invalid.",
            Type = "https://httpstatuses.com/400"
        };
        problem.Extensions["code"] = "validation_failed";
        problem.Extensions["correlationId"] = GetCorrelationId(httpContext);
        return problem;
    }

    private static string GetCorrelationId(HttpContext httpContext)
    {
        if (httpContext.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out object? item)
            && item is string correlationId
            && !string.IsNullOrWhiteSpace(correlationId))
        {
            return correlationId;
        }

        if (httpContext.Request.Headers.TryGetValue(CorrelationIdMiddleware.RequestHeaderName, out var header)
            && !string.IsNullOrWhiteSpace(header.ToString()))
        {
            return header.ToString();
        }

        return httpContext.TraceIdentifier;
    }

    private static string GetTitle(ErrorType type) =>
        type switch
        {
            ErrorType.Validation => "Validation failed",
            ErrorType.Unauthorized => "Authentication required",
            ErrorType.Forbidden => "Forbidden",
            ErrorType.NotFound => "Not found",
            ErrorType.Conflict => "Conflict",
            _ => "Unexpected error"
        };
}
