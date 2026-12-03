using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Contracts;

public sealed class OpenApiContractTests
{
    [Fact]
    public async Task DevelopmentOpenApiDocumentMatchesCheckedInSnapshot()
    {
        await using var factory = new ContractApiFactory("Development");
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        using HttpResponseMessage response = await client.GetAsync(
            "/openapi/v1.json",
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        JsonNode actual = JsonNode.Parse(await response.Content.ReadAsStringAsync(
            TestContext.Current.CancellationToken))!;
        string snapshotPath = Path.Combine(AppContext.BaseDirectory, "Contracts", "OpenApi", "v1.json");
        await using FileStream snapshotStream = File.OpenRead(snapshotPath);
        JsonNode expected = (await JsonNode.ParseAsync(
            snapshotStream,
            cancellationToken: TestContext.Current.CancellationToken))!;
        expected.AsObject().Remove("servers");
        actual.AsObject().Remove("servers");

        Assert.True(JsonNode.DeepEquals(expected, actual), "The generated OpenAPI document differs from OpenApi/v1.json.");
    }

    [Fact]
    public async Task OpenApiDocumentIsNotMappedOutsideDevelopment()
    {
        await using var factory = new ContractApiFactory("Production");
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });

        using HttpResponseMessage response = await client.GetAsync(
            "/openapi/v1.json",
            TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed class ContractApiFactory(string environment) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:todo-db"] = "Host=localhost;Database=todo;Username=postgres;Password=postgres"
                }));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<Api.Services.Identity.IIdentityEmailSender, NoopIdentityEmailSender>());
        }
    }

    private sealed class NoopIdentityEmailSender : Api.Services.Identity.IIdentityEmailSender
    {
        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
