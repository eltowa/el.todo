using Microsoft.AspNetCore.Antiforgery;

namespace Api.Common.Http;

/// <summary>
/// JWT bearer tokens are not attached automatically by the browser, so the API
/// no longer needs CSRF protection. The existing slice-level validation calls
/// stay in place and become no-ops through this implementation.
/// </summary>
public sealed class NoopAntiforgery : IAntiforgery
{
    private const string Placeholder = "csrf-disabled";
    private static readonly AntiforgeryTokenSet Empty = new(Placeholder, Placeholder, "__RequestVerificationToken", "X-XSRF-TOKEN");

    public AntiforgeryTokenSet GetAndStoreTokens(HttpContext httpContext) => Empty;

    public AntiforgeryTokenSet GetTokens(HttpContext httpContext) => Empty;

    public Task<bool> IsRequestValidAsync(HttpContext httpContext) => Task.FromResult(true);

    public Task ValidateRequestAsync(HttpContext httpContext) => Task.CompletedTask;

    public void SetCookieTokenAndHeader(HttpContext httpContext)
    {
    }
}
