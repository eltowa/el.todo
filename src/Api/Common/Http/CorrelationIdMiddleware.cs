namespace Api.Common.Http;

public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string ItemKey = "correlationId";
    public const string RequestHeaderName = "X-Correlation-ID";
    public const string ResponseHeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        string correlationId = GetCorrelationId(context);
        context.TraceIdentifier = correlationId;
        context.Items[ItemKey] = correlationId;
        // Security headers live in SecurityHeadersMiddleware; this middleware only
        // owns correlation so both concerns can evolve independently.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ResponseHeaderName] = correlationId;
            return Task.CompletedTask;
        });

        await next(context);
    }

    private static string GetCorrelationId(HttpContext context)
    {
        string candidate = context.Request.Headers[RequestHeaderName].ToString();
        if (candidate.Length is > 0 and <= 128
            && candidate.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
        {
            return candidate;
        }

        return context.TraceIdentifier;
    }
}
