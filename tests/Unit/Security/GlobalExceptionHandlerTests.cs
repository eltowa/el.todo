using System.Text.Json;

using Api.Common.Http;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Unit.Security;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task ReturnsGenericProblemDetailsWithoutLeakingExceptionDetails()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/v1/boom";
        context.Items[CorrelationIdMiddleware.ItemKey] = "correlation-500";
        context.Response.Body = new MemoryStream();

        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        bool handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException("secret database password"),
            TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);

        context.Response.Body.Position = 0;
        using JsonDocument json = await JsonDocument.ParseAsync(
            context.Response.Body,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("unexpected_error", json.RootElement.GetProperty("code").GetString());
        Assert.Equal("correlation-500", json.RootElement.GetProperty("correlationId").GetString());
        Assert.Equal("An unexpected error occurred.", json.RootElement.GetProperty("detail").GetString());

        string body = json.RootElement.GetRawText();
        Assert.DoesNotContain("secret database password", body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);
        Assert.DoesNotContain("at Unit.", body, StringComparison.Ordinal);
    }
}
