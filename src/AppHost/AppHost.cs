using Aspire.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

// `aspire publish` renders this AppHost as a Docker Compose deployment
// (compose.yaml + .env) using the compute environment below.
builder.AddDockerComposeEnvironment("compose")
    .WithDashboard(false);

var postgres = builder.AddPostgres("postgres");
var todoDb = postgres.AddDatabase("todo-db");
var redis = builder.AddRedis("redis");

string? capturePath = Environment.GetEnvironmentVariable("TODO_E2E_EMAIL_CAPTURE_PATH");
bool isE2E = !string.IsNullOrWhiteSpace(capturePath);

// `Hosting:Containers=true` (or TODO_USE_CONTAINERS=true) runs the API and the
// migrator from the repository Dockerfile instead of `dotnet run`, so the exact
// image that CI publishes can be smoke-tested locally. The default keeps the
// fast `dotnet` project path for day-to-day development.
bool useContainers = bool.TryParse(builder.Configuration["Hosting:Containers"], out bool configured)
    && configured;
if (!useContainers)
{
    useContainers = string.Equals(
        Environment.GetEnvironmentVariable("TODO_USE_CONTAINERS"),
        "true",
        StringComparison.OrdinalIgnoreCase);
}

// The Vue/Vite frontend is part of the Aspire model for local development.
// E2E only needs the API, so it is skipped there (and can be disabled with
// TODO_DISABLE_WEB=1, e.g. when only API coverage is being collected).
bool includeWeb = !isE2E && Environment.GetEnvironmentVariable("TODO_DISABLE_WEB") != "1";

if (useContainers)
{
    // Container mode: build and run the same image `just publish` and CI produce.
    var containerMigrator = builder.AddDockerfile("migrator", "../..", "Dockerfile")
        .WithEntrypoint("dotnet")
        .WithArgs("migrator/Migrator.dll")
        .WithReference(todoDb)
        .WaitFor(todoDb);

    var containerApi = builder.AddDockerfile("api", "../..", "Dockerfile")
        .WithHttpEndpoint(targetPort: 8080, name: "http")
        .WithReference(todoDb)
        .WithReference(redis)
        .WaitFor(todoDb)
        .WaitFor(redis)
        .WaitForCompletion(containerMigrator);
    containerApi.WithEnvironment("ASPNETCORE_HTTP_PORTS", "8080");

    if (isE2E)
    {
        containerApi.WithEnvironment("IdentityEmailCapture__Path", capturePath!);
    }
    else
    {
        var smtp = builder.AddPapercutSmtp("papercut");
        containerApi.WithReference(smtp).WaitFor(smtp);
    }

    if (includeWeb)
    {
        builder.AddViteApp("web", "../../web")
            .WithReference(containerApi.GetEndpoint("http"))
            .WaitFor(containerApi)
            .WithEnvironment("VITE_API_TARGET", containerApi.GetEndpoint("http"));
    }
}
else
{
    // Apply migrations before the API starts. The API waits for this resource to
    // exit successfully, so its background workers never query missing tables.
    var migrator = builder.AddDotnetProject("migrator", "../Migrator/Migrator.csproj")
        .WithReference(todoDb)
        .WaitFor(todoDb);

    var api = builder.AddDotnetProject(
            "api",
            "../Api/Api.csproj",
            options => options.LaunchProfileName = "https")
        .WithReference(todoDb)
        .WithReference(redis)
        .WaitFor(todoDb)
        .WaitFor(redis)
        .WaitForCompletion(migrator);

    if (isE2E)
    {
        api.WithEnvironment("IdentityEmailCapture__Path", capturePath)
            .WithEnvironment("ASPNETCORE_ENVIRONMENT", "E2E")
            .WithEnvironment("DOTNET_ENVIRONMENT", "E2E");
    }
    else
    {
        // Local development gets a real SMTP sink so registration and notification
        // emails do not fail when no mail server is installed on the host.
        var smtp = builder.AddPapercutSmtp("papercut");
        api.WithReference(smtp).WaitFor(smtp);
    }

    if (includeWeb)
    {
        builder.AddViteApp("web", "../../web")
            .WithReference(api)
            .WaitFor(api)
            .WithEnvironment("VITE_API_TARGET", api.GetEndpoint("https"));
    }
}

builder.Build().Run();
