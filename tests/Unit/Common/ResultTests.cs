using Api.Common.Http;

using ErrorOr;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using Xunit;

namespace Unit.Common;

public class ResultTests
{
    [Theory]
    [InlineData(ErrorType.Validation, 400)]
    [InlineData(ErrorType.Unauthorized, 401)]
    [InlineData(ErrorType.Forbidden, 403)]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.Unexpected, 500)]
    public void Error_type_maps_to_http_status(ErrorType type, int expectedStatus)
    {
        Error error = type switch
        {
            ErrorType.Validation => Error.Validation("code", "detail"),
            ErrorType.Unauthorized => Error.Unauthorized("code", "detail"),
            ErrorType.Forbidden => Error.Forbidden("code", "detail"),
            ErrorType.NotFound => Error.NotFound("code", "detail"),
            ErrorType.Conflict => Error.Conflict("code", "detail"),
            _ => Error.Unexpected("code", "detail")
        };

        Assert.Equal(expectedStatus, error.ToStatusCode());
    }

    [Fact]
    public void Custom_numeric_type_maps_to_http_status()
    {
        Assert.Equal(StatusCodes.Status410Gone, Error.Custom(410, "gone", "Gone.").ToStatusCode());
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, Error.Custom(413, "too_large", "Too large.").ToStatusCode());
    }

    [Fact]
    public void Problem_details_include_stable_code_detail_and_correlation_id()
    {
        Error error = Error.Validation("validation.failed", "One or more fields are invalid.");

        ProblemDetails problem = error.ToProblemDetails("correlation-123");

        Assert.Equal(400, problem.Status);
        Assert.Equal("validation.failed", problem.Extensions["code"]);
        Assert.Equal("One or more fields are invalid.", problem.Detail);
        Assert.Equal("correlation-123", problem.Extensions["correlationId"]);
    }

    [Fact]
    public void Multiple_validation_errors_produce_a_validation_problem_details()
    {
        var errors = new List<Error>
        {
            Error.Validation("title", "Title is required."),
            Error.Validation("dueAt", "Due date is invalid.")
        };

        ProblemDetails problem = errors.ToProblemDetails(new DefaultHttpContext());

        var validation = Assert.IsType<ValidationProblemDetails>(problem);
        Assert.Equal(400, validation.Status);
        Assert.Equal(2, validation.Errors.Count);
        Assert.Contains("title", validation.Errors.Keys);
        Assert.Contains("dueAt", validation.Errors.Keys);
    }
}
