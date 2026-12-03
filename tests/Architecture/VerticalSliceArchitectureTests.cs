using System.Reflection;
using System.Text.RegularExpressions;

using Api.Domain.Todos;
using Api.Infrastructure.Identity;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NetArchTest.Rules;

using Xunit;

namespace Architecture;

public sealed class VerticalSliceArchitectureTests
{
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;

    [Fact]
    public void FeatureSlicesDoNotDependOnOtherFeatureSlices()
    {
        string[] featureSlices = ApiAssembly.GetTypes()
            .Select(type => type.Namespace)
            .Where(name => name?.StartsWith("Api.Features.", StringComparison.Ordinal) == true
                && name.Split('.').Length >= 4)
            .Select(name => string.Join('.', name!.Split('.').Take(4)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        foreach (string source in featureSlices)
        {
            string sourceArea = source.Split('.')[2];
            foreach (string target in featureSlices.Where(target => target != source))
            {
                bool isSameAreaShared = target.Split('.')[2] == sourceArea
                    && target.Split('.')[3] == "_Shared";
                if (!isSameAreaShared)
                {
                    AssertNoDependency(source, target);
                }
            }
        }
    }

    [Fact]
    public void SharedLayersDoNotDependOnFeatures()
    {
        foreach (string area in new[] { "Common", "Domain", "Services", "Infrastructure" })
        {
            AssertNoDependency($"Api.{area}", "Api.Features");
        }
    }

    [Fact]
    public void DomainDoesNotDependOnFrameworkOrInfrastructure()
    {
        AssertNoDependency("Api.Domain", "Microsoft.EntityFrameworkCore");
        AssertNoDependency("Api.Domain", "Microsoft.AspNetCore");
        AssertNoDependency("Api.Domain", "Api.Infrastructure");
    }

    [Fact]
    public void EveryApiEndpointDeclaresAuthorizationOrAnonymousAccess()
    {
        using var factory = new ValidatingApiFactory();
        using HttpClient client = factory.CreateClient();

        RouteEndpoint[] endpoints = factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
            .ToArray();

        Assert.NotEmpty(endpoints);
        Assert.All(endpoints, endpoint =>
        {
            bool protectedEndpoint = endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null;
            bool anonymousEndpoint = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            Assert.True(protectedEndpoint || anonymousEndpoint,
                $"{endpoint.RoutePattern.RawText} must declare authorization or anonymous access.");
        });
    }

    [Fact]
    public void ApiSourceDoesNotUseSystemWallClockNow()
    {
        string apiRoot = Path.Combine(FindRepositoryRoot(), "src", "Api");
        string[] prohibited = ["DateTime.Now", "DateTime.UtcNow", "DateTimeOffset.UtcNow"];
        string[] violations = Directory.EnumerateFiles(apiRoot, "*.cs", SearchOption.AllDirectories)
            .SelectMany(path => File.ReadLines(path)
                .Select((line, index) => (path, line, index))
                .Where(entry => prohibited.Any(value => entry.line.Contains(value, StringComparison.Ordinal))
                    && !entry.line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                .Select(entry => $"{Path.GetRelativePath(apiRoot, entry.path)}:{entry.index + 1}: {entry.line.Trim()}"))
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void TodoRequestsDoNotAcceptActorOwnerOrUserIdentity()
    {
        Type[] requests = ApiAssembly.GetTypes()
            .Where(type => type.Namespace?.StartsWith("Api.Features.Todos.", StringComparison.Ordinal) == true
                && type.Name == "Request")
            .ToArray();
        Assert.NotEmpty(requests);

        string[] violations = requests
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => Regex.IsMatch(property.Name, "(actor|owner|user)(id)?$", RegexOptions.IgnoreCase))
                .Select(property => $"{type.FullName}.{property.Name}"))
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void IgnoreQueryFiltersIsLimitedToDeleteRestoreAndDeletedStateReads()
    {
        // Spec 10.2.2 and 10.12 allow-list state=deleted reads in GetTodos alongside the
        // delete/restore lifecycle slices. Any other use is a review failure.
        string apiRoot = Path.Combine(FindRepositoryRoot(), "src", "Api");
        string[] allowed = ["Features/Todos/DeleteTodo/", "Features/Todos/RestoreTodo/", "Features/Todos/GetTodos/"];
        string[] violations = Directory.EnumerateFiles(apiRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains("IgnoreQueryFilters(", StringComparison.Ordinal))
            .Where(path =>
            {
                string relative = Path.GetRelativePath(apiRoot, path).Replace('\\', '/');
                return !allowed.Any(prefix => relative.StartsWith(prefix, StringComparison.Ordinal));
            })
            .Select(path => Path.GetRelativePath(apiRoot, path))
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void ApplicationEntitiesDoNotDeclarePublicSetters()
    {
        Type[] entities = ApiAssembly.GetTypes()
            .Where(type => type.Namespace?.StartsWith("Api.Domain.", StringComparison.Ordinal) == true
                || type == typeof(UserSession)
                || type == typeof(TodoIdentityUser))
            .ToArray();
        Assert.NotEmpty(entities);

        string[] violations = entities
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(property => property.SetMethod?.IsPublic == true)
                .Select(property => $"{type.FullName}.{property.Name}"))
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void ApiDependencyInjectionProviderValidatesWithoutConstructorCycles()
    {
        using var factory = new ValidatingApiFactory();
        using HttpClient client = factory.CreateClient();

        _ = factory.Services.GetRequiredService<IEnumerable<Carter.ICarterModule>>().ToArray();
    }

    private static void AssertNoDependency(string sourceNamespace, string targetNamespace)
    {
        var result = Types.InAssembly(ApiAssembly)
            .That()
            .ResideInNamespaceMatching($"^{Regex.Escape(sourceNamespace)}(\\.|$)")
            .ShouldNot()
            .HaveDependencyOn(targetNamespace)
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"{sourceNamespace} must not depend on {targetNamespace}. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "src", "Api", "Program.cs")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private sealed class ValidatingApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseDefaultServiceProvider(options =>
            {
                options.ValidateOnBuild = true;
                options.ValidateScopes = true;
            });
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:todo-db"] = "Host=localhost;Database=architecture;Username=architecture;Password=architecture"
                }));
        }
    }
}
