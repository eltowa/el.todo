var builder = DistributedApplication.CreateBuilder(args);

builder.AddDockerComposeEnvironment("compose");

// Redis
var cache = builder.AddRedis("cache")
    .PublishAsDockerComposeService((resource, service) =>
    {
        service.Name = "redis";
    });

// PostgreSQL server
var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .PublishAsDockerComposeService((resource, service) =>
    {
        service.Name = "postgres";
    });

// Logical database
var database = postgres.AddDatabase("database");

// API
var api = builder.AddDotnetProject(
        "api",
        "../Api/Api.csproj")
    .WithReference(cache)
    .WithReference(database)
    .WaitFor(cache)
    .WaitFor(postgres)
    .PublishAsDockerComposeService((resource, service) =>
    {
        service.Name = "api";
    });

builder.Build().Run();
