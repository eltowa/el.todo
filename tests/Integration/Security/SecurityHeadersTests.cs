using System.Net;

using Api.Common.Http;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;

using Xunit;

namespace Integration.Security;

[Trait("Category", "Security")]
public sealed class SecurityHeadersTests
{
    [Fact]
    public async Task CorrelationIdMatchesTraceIdentifierAndResponseHeader()
    {
        const string correlationId = "middleware-test-123";
        string? traceIdentifier = null;
        string? itemCorrelationId = null;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        await using WebApplication app = builder.Build();
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.Run(http =>
        {
            traceIdentifier = http.TraceIdentifier;
            itemCorrelationId = http.Items[CorrelationIdMiddleware.ItemKey] as string;
            return http.Response.WriteAsync("ok");
        });
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "/");
        request.Headers.Add(CorrelationIdMiddleware.RequestHeaderName, correlationId);

        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(correlationId, traceIdentifier);
        Assert.Equal(correlationId, itemCorrelationId);
        Assert.Equal(correlationId, response.Headers.GetValues(CorrelationIdMiddleware.ResponseHeaderName).Single());
    }

    [Fact]
    public async Task CorrelationAndSecurityHeadersArePresentOnSuccessErrorAndRedirect()
    {
        using var factory = new SecurityApiFactory("Staging", forceHttpsRedirect: true);
        using HttpClient httpsClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://example.com"),
            AllowAutoRedirect = false
        });

        using HttpRequestMessage successRequest = new(HttpMethod.Get, "/api/v1/auth/antiforgery");
        successRequest.Headers.Add("X-Correlation-ID", "security-success-123");
        using HttpResponseMessage success = await httpsClient.SendAsync(successRequest);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        await AssertCorrelation(success, "security-success-123");
        AssertSecurityHeaders(success);
        Assert.Contains("max-age=", success.Headers.GetValues("Strict-Transport-Security").Single());

        using HttpRequestMessage errorRequest = new(HttpMethod.Get, "/api/v1/me");
        errorRequest.Headers.Add("X-Correlation-ID", "security-error-456");
        using HttpResponseMessage error = await httpsClient.SendAsync(errorRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        await AssertCorrelation(error, "security-error-456");
        AssertSecurityHeaders(error);

        using HttpClient httpClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://example.com"),
            AllowAutoRedirect = false
        });
        using HttpRequestMessage redirectRequest = new(HttpMethod.Get, "/api/v1/auth/antiforgery");
        redirectRequest.Headers.Add("X-Correlation-ID", "security-redirect-789");
        using HttpResponseMessage redirect = await httpClient.SendAsync(redirectRequest);
        Assert.Equal(HttpStatusCode.TemporaryRedirect, redirect.StatusCode);
        await AssertCorrelation(redirect, "security-redirect-789");
        AssertSecurityHeaders(redirect);
    }

    [Fact]
    public async Task HstsIsOmittedOnlyInDevelopment()
    {
        using var stagingFactory = new SecurityApiFactory("Staging", forceHttpsRedirect: false);
        using HttpClient stagingClient = stagingFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://example.com")
        });
        using HttpResponseMessage staging = await stagingClient.GetAsync("/api/v1/auth/antiforgery");
        Assert.True(staging.Headers.Contains("Strict-Transport-Security"));

        using var developmentFactory = new SecurityApiFactory("Development", forceHttpsRedirect: false);
        using HttpClient developmentClient = developmentFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://example.com")
        });
        using HttpResponseMessage development = await developmentClient.GetAsync("/api/v1/auth/antiforgery");
        Assert.False(development.Headers.Contains("Strict-Transport-Security"));
    }

    private static async Task AssertCorrelation(HttpResponseMessage response, string expected)
    {
        Assert.Equal(expected, response.Headers.GetValues("X-Correlation-Id").Single());
        string body = await response.Content.ReadAsStringAsync();
        if (body.Contains("correlationId", StringComparison.Ordinal))
        {
            using var json = System.Text.Json.JsonDocument.Parse(body);
            Assert.Equal(expected, json.RootElement.GetProperty("correlationId").GetString());
        }
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("same-origin", response.Headers.GetValues("Cross-Origin-Opener-Policy").Single());
        Assert.Equal("same-origin", response.Headers.GetValues("Cross-Origin-Resource-Policy").Single());
        Assert.Equal("none", response.Headers.GetValues("X-Permitted-Cross-Domain-Policies").Single());
        Assert.Contains("camera=()", response.Headers.GetValues("Permissions-Policy").Single());
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("no-store", response.Headers.GetValues("Cache-Control"));
    }

    [Fact]
    public async Task CrossOriginRequestsDoNotReceiveCorsPermission()
    {
        using var factory = new SecurityApiFactory("Staging", forceHttpsRedirect: false);
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://example.com")
        });

        using HttpRequestMessage request = new(HttpMethod.Options, "/api/v1/auth/antiforgery");
        request.Headers.Add("Origin", "https://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        using HttpResponseMessage response = await client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    private sealed class SecurityApiFactory(string environment, bool forceHttpsRedirect)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            if (forceHttpsRedirect) builder.UseSetting("https_port", "443");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:todo-db"] = "Host=localhost;Database=headers;Username=headers;Password=headers",
                    ["https_port"] = forceHttpsRedirect ? "443" : null
                }));
        }
    }
}
