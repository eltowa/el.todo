namespace Api.Common.Http;

/// <summary>
/// Adds the OWASP-recommended response headers to every response. API responses
/// also get a locked-down CSP, no-store caching and no cross-origin exposure;
/// the Scalar UI keeps its own headers so the interactive reference still works.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string ApiPrefix = "/api";
    private const string PermissionsPolicy =
        "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), " +
        "microphone=(), payment=(), usb=()";

    public async Task InvokeAsync(HttpContext context)
    {
        bool isApiRequest = context.Request.Path.StartsWithSegments(ApiPrefix);

        context.Response.OnStarting(() =>
        {
            IHeaderDictionary headers = context.Response.Headers;

            // A05:2021 Security misconfiguration.
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = PermissionsPolicy;
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers["X-Permitted-Cross-Domain-Policies"] = "none";

            if (isApiRequest)
            {
                // The API only returns JSON, so nothing should be loaded or framed.
                headers["Content-Security-Policy"] =
                    "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

                // Tokens, user data and problem details must never be cached.
                headers["Cache-Control"] = "no-store";
                headers["Pragma"] = "no-cache";
            }

            return Task.CompletedTask;
        });

        await next(context);
    }
}
