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
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ResponseHeaderName] = correlationId;
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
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
