Task 7 staged-tree review package
Base tree: d3ea5e71ec165194513e62d9557ea90765fef09a
Head tree: 63ed52edf6caf9cc7523ca26d9e408df5d9b693d

 src/Api/Common/Http/CorrelationIdMiddleware.cs     |  36 ++++
 src/Api/Common/Http/ProblemDetailsExtensions.cs    |   4 +-
 src/Api/Program.cs                                 |   5 +
 tests/Architecture/Architecture.csproj             |   1 +
 .../Architecture/VerticalSliceArchitectureTests.cs | 208 +++++++++++++++++++++
 .../Features/Identity/IdentityIntegrationTests.cs  |   1 +
 .../Security/AuthorizationSweepTests.cs            | 104 +++++++++++
 tests/Integration/Security/CsrfTests.cs            |  94 ++++++++++
 tests/Integration/Security/LogLeakTests.cs         | 153 +++++++++++++++
 tests/Integration/Security/SecurityHeadersTests.cs | 103 ++++++++++
 10 files changed, 707 insertions(+), 2 deletions(-)

Full diff:
diff --git a/src/Api/Common/Http/CorrelationIdMiddleware.cs b/src/Api/Common/Http/CorrelationIdMiddleware.cs
new file mode 100644
index 0000000..8c2af25
--- /dev/null
+++ b/src/Api/Common/Http/CorrelationIdMiddleware.cs
@@ -0,0 +1,36 @@
+namespace Api.Common.Http;
+
+public sealed class CorrelationIdMiddleware(RequestDelegate next)
+{
+    public const string ItemKey = "correlationId";
+    public const string RequestHeaderName = "X-Correlation-ID";
+    public const string ResponseHeaderName = "X-Correlation-Id";
+
+    public async Task InvokeAsync(HttpContext context)
+    {
+        string correlationId = GetCorrelationId(context);
+        context.Items[ItemKey] = correlationId;
+        context.Response.OnStarting(() =>
+        {
+            context.Response.Headers[ResponseHeaderName] = correlationId;
+            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
+            context.Response.Headers["Referrer-Policy"] = "no-referrer";
+            return Task.CompletedTask;
+        });
+
+        await next(context);
+    }
+
+    private static string GetCorrelationId(HttpContext context)
+    {
+        string candidate = context.Request.Headers[RequestHeaderName].ToString();
+        if (candidate.Length is > 0 and <= 128
+            && candidate.All(character =>
+                char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
+        {
+            return candidate;
+        }
+
+        return context.TraceIdentifier;
+    }
+}
diff --git a/src/Api/Common/Http/ProblemDetailsExtensions.cs b/src/Api/Common/Http/ProblemDetailsExtensions.cs
index 9660815..31ec719 100644
--- a/src/Api/Common/Http/ProblemDetailsExtensions.cs
+++ b/src/Api/Common/Http/ProblemDetailsExtensions.cs
@@ -41,28 +41,28 @@ public static class ProblemDetailsExtensions
         }
 
         return problem;
     }
 
     public static ProblemDetails ToProblemDetails(this Error error, HttpContext httpContext) =>
         error.ToProblemDetails(GetCorrelationId(httpContext));
 
     private static string GetCorrelationId(HttpContext httpContext)
     {
-        if (httpContext.Items.TryGetValue("correlationId", out object? item)
+        if (httpContext.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out object? item)
             && item is string correlationId
             && !string.IsNullOrWhiteSpace(correlationId))
         {
             return correlationId;
         }
 
-        if (httpContext.Request.Headers.TryGetValue("X-Correlation-ID", out var header)
+        if (httpContext.Request.Headers.TryGetValue(CorrelationIdMiddleware.RequestHeaderName, out var header)
             && !string.IsNullOrWhiteSpace(header.ToString()))
         {
             return header.ToString();
         }
 
         return httpContext.TraceIdentifier;
     }
 
     private static string GetTitle(ErrorKind kind) =>
         kind switch
diff --git a/src/Api/Program.cs b/src/Api/Program.cs
index 929473a..f256d73 100644
--- a/src/Api/Program.cs
+++ b/src/Api/Program.cs
@@ -121,18 +121,23 @@ builder.Services.AddAuthentication(options =>
 builder.Services.AddAuthorization();
 builder.Services.AddEndpoints();
 
 var app = builder.Build();
 
 if (app.Environment.IsDevelopment())
 {
     app.MapOpenApi();
 }
 
+app.UseMiddleware<CorrelationIdMiddleware>();
+if (!app.Environment.IsDevelopment())
+{
+    app.UseHsts();
+}
 app.UseHttpsRedirection();
 app.UseAuthentication();
 app.UseAuthorization();
 app.UseAntiforgery();
 app.MapDefaultEndpoints();
 app.MapEndpoints();
 
 app.Run();
diff --git a/tests/Architecture/Architecture.csproj b/tests/Architecture/Architecture.csproj
index b0a6460..4897f73 100644
--- a/tests/Architecture/Architecture.csproj
+++ b/tests/Architecture/Architecture.csproj
@@ -3,16 +3,17 @@
     <TargetFramework>net11.0</TargetFramework>
     <Nullable>enable</Nullable>
     <ImplicitUsings>enable</ImplicitUsings>
   </PropertyGroup>
 
   <ItemGroup>
     <PackageReference Include="Microsoft.NET.Test.Sdk" />
     <PackageReference Include="xunit.v3" />
     <PackageReference Include="xunit.runner.visualstudio" />
     <PackageReference Include="NetArchTest.Rules" />
+    <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" />
   </ItemGroup>
 
   <ItemGroup>
     <ProjectReference Include="../../src/Api/Api.csproj" />
   </ItemGroup>
 </Project>
diff --git a/tests/Architecture/VerticalSliceArchitectureTests.cs b/tests/Architecture/VerticalSliceArchitectureTests.cs
new file mode 100644
index 0000000..2617a3b
--- /dev/null
+++ b/tests/Architecture/VerticalSliceArchitectureTests.cs
@@ -0,0 +1,208 @@
+using System.Reflection;
+using System.Text.RegularExpressions;
+using Api.Domain.Todos;
+using Api.Infrastructure.Identity;
+using Microsoft.AspNetCore.Authorization;
+using Microsoft.AspNetCore.Hosting;
+using Microsoft.AspNetCore.Mvc.Testing;
+using Microsoft.AspNetCore.Routing;
+using Microsoft.Extensions.Configuration;
+using Microsoft.Extensions.DependencyInjection;
+using NetArchTest.Rules;
+using Xunit;
+
+namespace Architecture;
+
+public sealed class VerticalSliceArchitectureTests
+{
+    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;
+
+    [Fact]
+    public void FeatureSlicesDoNotDependOnOtherFeatureSlices()
+    {
+        string[] featureSlices = ApiAssembly.GetTypes()
+            .Select(type => type.Namespace)
+            .Where(name => name?.StartsWith("Api.Features.", StringComparison.Ordinal) == true
+                && name.Split('.').Length >= 4)
+            .Select(name => string.Join('.', name!.Split('.').Take(4)))
+            .Distinct(StringComparer.Ordinal)
+            .ToArray();
+
+        foreach (string source in featureSlices)
+        {
+            string sourceArea = source.Split('.')[2];
+            foreach (string target in featureSlices.Where(target => target != source))
+            {
+                bool isSameAreaShared = target.Split('.')[2] == sourceArea
+                    && target.Split('.')[3] == "_Shared";
+                if (!isSameAreaShared)
+                {
+                    AssertNoDependency(source, target);
+                }
+            }
+        }
+    }
+
+    [Fact]
+    public void SharedLayersDoNotDependOnFeatures()
+    {
+        foreach (string area in new[] { "Common", "Domain", "Services", "Infrastructure" })
+        {
+            AssertNoDependency($"Api.{area}", "Api.Features");
+        }
+    }
+
+    [Fact]
+    public void DomainDoesNotDependOnFrameworkOrInfrastructure()
+    {
+        AssertNoDependency("Api.Domain", "Microsoft.EntityFrameworkCore");
+        AssertNoDependency("Api.Domain", "Microsoft.AspNetCore");
+        AssertNoDependency("Api.Domain", "Api.Infrastructure");
+    }
+
+    [Fact]
+    public void EveryApiEndpointDeclaresAuthorizationOrAnonymousAccess()
+    {
+        using var factory = new ValidatingApiFactory();
+        using HttpClient client = factory.CreateClient();
+
+        RouteEndpoint[] endpoints = factory.Services.GetServices<EndpointDataSource>()
+            .SelectMany(source => source.Endpoints)
+            .OfType<RouteEndpoint>()
+            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
+            .ToArray();
+
+        Assert.NotEmpty(endpoints);
+        Assert.All(endpoints, endpoint =>
+        {
+            bool protectedEndpoint = endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null;
+            bool anonymousEndpoint = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
+            Assert.True(protectedEndpoint || anonymousEndpoint,
+                $"{endpoint.RoutePattern.RawText} must declare authorization or anonymous access.");
+        });
+    }
+
+    [Fact]
+    public void ApiSourceDoesNotUseSystemWallClockNow()
+    {
+        string apiRoot = Path.Combine(FindRepositoryRoot(), "src", "Api");
+        string[] prohibited = ["DateTime.Now", "DateTime.UtcNow", "DateTimeOffset.UtcNow"];
+        string[] violations = Directory.EnumerateFiles(apiRoot, "*.cs", SearchOption.AllDirectories)
+            .SelectMany(path => File.ReadLines(path)
+                .Select((line, index) => (path, line, index))
+                .Where(entry => prohibited.Any(value => entry.line.Contains(value, StringComparison.Ordinal))
+                    && !entry.line.TrimStart().StartsWith("//", StringComparison.Ordinal))
+                .Select(entry => $"{Path.GetRelativePath(apiRoot, entry.path)}:{entry.index + 1}: {entry.line.Trim()}"))
+            .ToArray();
+
+        Assert.Empty(violations);
+    }
+
+    [Fact]
+    public void TodoRequestsDoNotAcceptActorOwnerOrUserIdentity()
+    {
+        Type[] requests = ApiAssembly.GetTypes()
+            .Where(type => type.Namespace?.StartsWith("Api.Features.Todos.", StringComparison.Ordinal) == true
+                && type.Name == "Request")
+            .ToArray();
+        Assert.NotEmpty(requests);
+
+        string[] violations = requests
+            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
+                .Where(property => Regex.IsMatch(property.Name, "(actor|owner|user)(id)?$", RegexOptions.IgnoreCase))
+                .Select(property => $"{type.FullName}.{property.Name}"))
+            .ToArray();
+
+        Assert.Empty(violations);
+    }
+
+    [Fact]
+    public void IgnoreQueryFiltersIsLimitedToDeleteAndRestoreLifecycleSlices()
+    {
+        string apiRoot = Path.Combine(FindRepositoryRoot(), "src", "Api");
+        string[] violations = Directory.EnumerateFiles(apiRoot, "*.cs", SearchOption.AllDirectories)
+            .Where(path => File.ReadAllText(path).Contains("IgnoreQueryFilters(", StringComparison.Ordinal))
+            .Where(path =>
+            {
+                string relative = Path.GetRelativePath(apiRoot, path).Replace('\\', '/');
+                return !relative.StartsWith("Features/Todos/DeleteTodo/", StringComparison.Ordinal)
+                    && !relative.StartsWith("Features/Todos/RestoreTodo/", StringComparison.Ordinal);
+            })
+            .Select(path => Path.GetRelativePath(apiRoot, path))
+            .ToArray();
+
+        Assert.Empty(violations);
+    }
+
+    [Fact]
+    public void ApplicationEntitiesDoNotDeclarePublicSetters()
+    {
+        Type[] entities = ApiAssembly.GetTypes()
+            .Where(type => type.Namespace?.StartsWith("Api.Domain.", StringComparison.Ordinal) == true
+                || type == typeof(UserSession)
+                || type == typeof(TodoIdentityUser))
+            .ToArray();
+        Assert.NotEmpty(entities);
+
+        string[] violations = entities
+            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
+                .Where(property => property.SetMethod?.IsPublic == true)
+                .Select(property => $"{type.FullName}.{property.Name}"))
+            .ToArray();
+
+        Assert.Empty(violations);
+    }
+
+    [Fact]
+    public void ApiDependencyInjectionProviderValidatesWithoutConstructorCycles()
+    {
+        using var factory = new ValidatingApiFactory();
+        using HttpClient client = factory.CreateClient();
+
+        _ = factory.Services.GetRequiredService<IEnumerable<Api.Common.Http.IEndpoint>>().ToArray();
+    }
+
+    private static void AssertNoDependency(string sourceNamespace, string targetNamespace)
+    {
+        var result = Types.InAssembly(ApiAssembly)
+            .That()
+            .ResideInNamespaceMatching($"^{Regex.Escape(sourceNamespace)}(\\.|$)")
+            .ShouldNot()
+            .HaveDependencyOn(targetNamespace)
+            .GetResult();
+
+        Assert.True(result.IsSuccessful,
+            $"{sourceNamespace} must not depend on {targetNamespace}. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
+    }
+
+    private static string FindRepositoryRoot()
+    {
+        DirectoryInfo? directory = new(AppContext.BaseDirectory);
+        while (directory is not null
+            && !File.Exists(Path.Combine(directory.FullName, "src", "Api", "Program.cs")))
+        {
+            directory = directory.Parent;
+        }
+
+        Assert.NotNull(directory);
+        return directory!.FullName;
+    }
+
+    private sealed class ValidatingApiFactory : WebApplicationFactory<Program>
+    {
+        protected override void ConfigureWebHost(IWebHostBuilder builder)
+        {
+            builder.UseEnvironment("Testing");
+            builder.UseDefaultServiceProvider(options =>
+            {
+                options.ValidateOnBuild = true;
+                options.ValidateScopes = true;
+            });
+            builder.ConfigureAppConfiguration((_, configuration) =>
+                configuration.AddInMemoryCollection(new Dictionary<string, string?>
+                {
+                    ["ConnectionStrings:todo-db"] = "Host=localhost;Database=architecture;Username=architecture;Password=architecture"
+                }));
+        }
+    }
+}
diff --git a/tests/Integration/Features/Identity/IdentityIntegrationTests.cs b/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
index 068f06b..faa8a93 100644
--- a/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
+++ b/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
@@ -7,20 +7,21 @@ using Microsoft.AspNetCore.Hosting;
 using Microsoft.AspNetCore.Mvc.Testing;
 using Microsoft.AspNetCore.TestHost;
 using Microsoft.EntityFrameworkCore;
 using Microsoft.Extensions.DependencyInjection;
 using Microsoft.Extensions.Configuration;
 using Xunit;
 
 namespace Integration.Features.Identity;
 
 [Collection("Postgres")]
+[Trait("Category", "Security")]
 public sealed class IdentityIntegrationTests(PostgresApiFixture fixture) : IAsyncLifetime
 {
     private IdentityApiFactory _factory = null!;
     private HttpClient _client = null!;
 
     public async ValueTask InitializeAsync()
     {
         await fixture.ResetAsync(TestContext.Current.CancellationToken);
         _factory = new IdentityApiFactory(fixture.ConnectionString);
         _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
diff --git a/tests/Integration/Security/AuthorizationSweepTests.cs b/tests/Integration/Security/AuthorizationSweepTests.cs
new file mode 100644
index 0000000..1110580
--- /dev/null
+++ b/tests/Integration/Security/AuthorizationSweepTests.cs
@@ -0,0 +1,104 @@
+using System.Net;
+using System.Net.Http.Json;
+using Integration.Features.Todos;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Security;
+
+[Collection("Postgres")]
+[Trait("Category", "Security")]
+public sealed class AuthorizationSweepTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task AnotherUserCannotObserveOrMutateAnyPersonalTodoLifecycleState()
+    {
+        await RegisterLoginAsync("authorization-owner@example.com");
+        string ownerAntiforgery = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = CreatePost("/api/v1/todos", ownerAntiforgery);
+        create.Content = JsonContent.Create(new { title = "Private todo", priority = "Low" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
+        Uri todo = created.Headers.Location!;
+
+        using HttpClient other = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("https://localhost"),
+            HandleCookies = true,
+            AllowAutoRedirect = false
+        });
+        await RegisterAndLoginAsync(other, "authorization-other@example.com");
+        string otherAntiforgery = await IssueAntiforgeryTokenAsync(other);
+
+        using HttpResponseMessage list = await other.GetAsync("/api/v1/todos");
+        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
+        Assert.DoesNotContain("Private todo", await list.Content.ReadAsStringAsync(), StringComparison.Ordinal);
+
+        using HttpResponseMessage detail = await other.GetAsync(todo);
+        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
+
+        using HttpRequestMessage update = new(HttpMethod.Patch, todo);
+        update.Headers.Add("X-XSRF-TOKEN", otherAntiforgery);
+        update.Headers.Add("If-Match", "W/\"1\"");
+        update.Content = JsonContent.Create(new { title = "Stolen update" });
+        using HttpResponseMessage updated = await other.SendAsync(update);
+        Assert.Equal(HttpStatusCode.NotFound, updated.StatusCode);
+
+        using HttpResponseMessage completed = await other.SendAsync(
+            CreatePost($"{todo}/complete", otherAntiforgery));
+        Assert.Equal(HttpStatusCode.NotFound, completed.StatusCode);
+
+        using HttpResponseMessage reopened = await other.SendAsync(
+            CreatePost($"{todo}/reopen", otherAntiforgery));
+        Assert.Equal(HttpStatusCode.NotFound, reopened.StatusCode);
+
+        using HttpRequestMessage foreignDelete = new(HttpMethod.Delete, todo);
+        foreignDelete.Headers.Add("X-XSRF-TOKEN", otherAntiforgery);
+        using HttpResponseMessage deletedByOther = await other.SendAsync(foreignDelete);
+        Assert.Equal(HttpStatusCode.NotFound, deletedByOther.StatusCode);
+
+        using HttpRequestMessage ownerDelete = new(HttpMethod.Delete, todo);
+        ownerDelete.Headers.Add("X-XSRF-TOKEN", ownerAntiforgery);
+        using HttpResponseMessage deleted = await Client.SendAsync(ownerDelete);
+        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
+
+        using HttpResponseMessage restoredByOther = await other.SendAsync(
+            CreatePost($"{todo}/restore", otherAntiforgery));
+        Assert.Equal(HttpStatusCode.NotFound, restoredByOther.StatusCode);
+    }
+
+    private async Task RegisterAndLoginAsync(HttpClient client, string email)
+    {
+        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
+            new { email, password = "Strong Password 123", displayName = "Other User" });
+        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
+        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
+        Assert.NotNull(registration);
+
+        string token = Factory.EmailSender.ConfirmationTokenFor(email);
+        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
+            new { userId = registration!.UserId, token });
+        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
+
+        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login",
+            new { email, password = "Strong Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
+    }
+
+    private static async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
+    {
+        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
+        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
+        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
+        Assert.False(string.IsNullOrWhiteSpace(body?.Token));
+        return body!.Token;
+    }
+
+    private static HttpRequestMessage CreatePost(string path, string antiforgery)
+    {
+        var request = new HttpRequestMessage(HttpMethod.Post, path);
+        request.Headers.Add("X-XSRF-TOKEN", antiforgery);
+        return request;
+    }
+
+}
diff --git a/tests/Integration/Security/CsrfTests.cs b/tests/Integration/Security/CsrfTests.cs
new file mode 100644
index 0000000..dd29074
--- /dev/null
+++ b/tests/Integration/Security/CsrfTests.cs
@@ -0,0 +1,94 @@
+using System.Net;
+using System.Net.Http.Json;
+using Integration.Features.Todos;
+using Integration.Fixtures;
+using Xunit;
+
+namespace Integration.Security;
+
+[Collection("Postgres")]
+[Trait("Category", "Security")]
+public sealed class CsrfTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
+{
+    [Fact]
+    public async Task AuthenticatedStateChangingRoutesRejectMissingAntiforgery()
+    {
+        await RegisterLoginAsync("csrf-security@example.com");
+        string token = await IssueAntiforgeryTokenAsync();
+        using HttpRequestMessage create = Post("/api/v1/todos", token);
+        create.Content = JsonContent.Create(new { title = "CSRF target", priority = "Low" });
+        using HttpResponseMessage created = await Client.SendAsync(create);
+        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
+        Uri todo = created.Headers.Location!;
+
+        using HttpResponseMessage createWithoutToken = await Client.PostAsJsonAsync("/api/v1/todos",
+            new { title = "Missing token", priority = "Low" });
+        await AssertAntiforgeryRejected(createWithoutToken);
+
+        using HttpRequestMessage update = new(HttpMethod.Patch, todo);
+        update.Headers.Add("If-Match", "W/\"1\"");
+        update.Content = JsonContent.Create(new { title = "Updated without token" });
+        using HttpResponseMessage updateWithoutToken = await Client.SendAsync(update);
+        await AssertAntiforgeryRejected(updateWithoutToken);
+
+        using HttpResponseMessage completeWithoutToken = await Client.PostAsync($"{todo}/complete", null);
+        await AssertAntiforgeryRejected(completeWithoutToken);
+
+        using HttpResponseMessage reopenWithoutToken = await Client.PostAsync($"{todo}/reopen", null);
+        await AssertAntiforgeryRejected(reopenWithoutToken);
+
+        using HttpResponseMessage deleteWithoutToken = await Client.DeleteAsync(todo);
+        await AssertAntiforgeryRejected(deleteWithoutToken);
+
+        using HttpRequestMessage ownerDelete = new(HttpMethod.Delete, todo);
+        ownerDelete.Headers.Add("X-XSRF-TOKEN", token);
+        using HttpResponseMessage deleted = await Client.SendAsync(ownerDelete);
+        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
+
+        using HttpResponseMessage restoreWithoutToken = await Client.PostAsync($"{todo}/restore", null);
+        await AssertAntiforgeryRejected(restoreWithoutToken);
+
+        using HttpResponseMessage logoutWithoutToken = await Client.PostAsync("/api/v1/auth/logout", null);
+        await AssertAntiforgeryRejected(logoutWithoutToken);
+
+        using HttpResponseMessage passwordWithoutToken = await Client.PutAsJsonAsync("/api/v1/me/password",
+            new { currentPassword = "Strong Password 123", newPassword = "Another Strong Password 123" });
+        await AssertAntiforgeryRejected(passwordWithoutToken);
+    }
+
+    [Fact]
+    public async Task AnonymousIdentityEndpointsRemainExemptFromAntiforgery()
+    {
+        const string email = "anonymous-csrf@example.com";
+        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
+            new { email, password = "Strong Password 123", displayName = "No CSRF Needed" });
+        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
+        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
+        Assert.NotNull(registration);
+
+        string confirmationToken = Factory.EmailSender.ConfirmationTokenFor(email);
+        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email",
+            new { userId = registration!.UserId, token = confirmationToken });
+        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
+
+        using HttpResponseMessage resetRequested = await Client.PostAsJsonAsync("/api/v1/auth/forgot-password",
+            new { email });
+        Assert.Equal(HttpStatusCode.Accepted, resetRequested.StatusCode);
+    }
+
+    private static HttpRequestMessage Post(string path, string token)
+    {
+        var request = new HttpRequestMessage(HttpMethod.Post, path);
+        request.Headers.Add("X-XSRF-TOKEN", token);
+        return request;
+    }
+
+    private static async Task AssertAntiforgeryRejected(HttpResponseMessage response)
+    {
+        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
+        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
+        Assert.Equal("antiforgery_invalid", problem?.Code);
+    }
+
+    private sealed record ProblemResponse(string Code);
+}
diff --git a/tests/Integration/Security/LogLeakTests.cs b/tests/Integration/Security/LogLeakTests.cs
new file mode 100644
index 0000000..139970e
--- /dev/null
+++ b/tests/Integration/Security/LogLeakTests.cs
@@ -0,0 +1,153 @@
+using System.Collections.Concurrent;
+using System.Net;
+using System.Net.Http.Json;
+using Api.Services.Identity;
+using Integration.Fixtures;
+using Microsoft.AspNetCore.Hosting;
+using Microsoft.AspNetCore.Mvc.Testing;
+using Microsoft.AspNetCore.TestHost;
+using Microsoft.EntityFrameworkCore;
+using Microsoft.Extensions.Configuration;
+using Microsoft.Extensions.DependencyInjection;
+using Microsoft.Extensions.Logging;
+using Xunit;
+
+namespace Integration.Security;
+
+[Collection("Postgres")]
+[Trait("Category", "Security")]
+public sealed class LogLeakTests(PostgresApiFixture fixture) : IAsyncLifetime
+{
+    private readonly CapturingLoggerProvider _logs = new();
+    private IdentityApiFactory _factory = null!;
+    private HttpClient _client = null!;
+
+    public async ValueTask InitializeAsync()
+    {
+        await fixture.ResetAsync(TestContext.Current.CancellationToken);
+        _factory = new IdentityApiFactory(fixture.ConnectionString, _logs);
+        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("https://localhost"),
+            HandleCookies = true,
+            AllowAutoRedirect = false
+        });
+    }
+
+    public async ValueTask DisposeAsync()
+    {
+        _client.Dispose();
+        await _factory.DisposeAsync();
+        _logs.Dispose();
+    }
+
+    [Fact]
+    public async Task IdentityLogsNeverContainEmailPasswordOrIdentityTokens()
+    {
+        const string email = "private-log-check@example.com";
+        const string password = "Secret Password 123";
+        const string replacementPassword = "Replacement Secret 123";
+
+        using HttpResponseMessage registered = await _client.PostAsJsonAsync("/api/v1/auth/register",
+            new { email, password, displayName = "Private" });
+        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
+        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
+        Assert.NotNull(registration);
+        string confirmationToken = _factory.EmailSender.ConfirmationTokenFor(email);
+
+        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
+            new { userId = registration!.UserId, token = confirmationToken });
+        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
+
+        using HttpResponseMessage login = await _client.PostAsJsonAsync("/api/v1/auth/login",
+            new { email, password, persistent = false });
+        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
+
+        using HttpResponseMessage resetRequested = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password",
+            new { email });
+        Assert.Equal(HttpStatusCode.Accepted, resetRequested.StatusCode);
+        string resetToken = _factory.EmailSender.ResetTokenFor(email);
+
+        using HttpResponseMessage reset = await _client.PostAsJsonAsync("/api/v1/auth/reset-password",
+            new { email, token = resetToken, newPassword = replacementPassword });
+        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
+
+        string logOutput = _logs.Output;
+        Assert.DoesNotContain(email, logOutput, StringComparison.OrdinalIgnoreCase);
+        Assert.DoesNotContain(password, logOutput, StringComparison.Ordinal);
+        Assert.DoesNotContain(replacementPassword, logOutput, StringComparison.Ordinal);
+        Assert.DoesNotContain(confirmationToken, logOutput, StringComparison.Ordinal);
+        Assert.DoesNotContain(resetToken, logOutput, StringComparison.Ordinal);
+    }
+
+    private sealed record RegisterResponse(Guid UserId);
+
+    private sealed class IdentityApiFactory(string connectionString, ILoggerProvider provider)
+        : WebApplicationFactory<Program>
+    {
+        public CapturingIdentityEmailSender EmailSender { get; } = new();
+
+        protected override void ConfigureWebHost(IWebHostBuilder builder)
+        {
+            builder.UseEnvironment("Testing");
+            builder.ConfigureLogging(logging => logging.AddProvider(provider));
+            builder.ConfigureAppConfiguration((_, config) =>
+                config.AddInMemoryCollection(new Dictionary<string, string?>
+                {
+                    ["ConnectionStrings:todo-db"] = connectionString
+                }));
+            builder.ConfigureTestServices(services =>
+                services.AddSingleton<IIdentityEmailSender>(EmailSender));
+        }
+    }
+
+    private sealed class CapturingIdentityEmailSender : IIdentityEmailSender
+    {
+        private readonly ConcurrentDictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);
+        private readonly ConcurrentDictionary<string, string> _reset = new(StringComparer.OrdinalIgnoreCase);
+
+        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
+        {
+            _confirmation[email] = token;
+            return Task.CompletedTask;
+        }
+
+        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
+        {
+            _reset[email] = token;
+            return Task.CompletedTask;
+        }
+
+        public string ConfirmationTokenFor(string email) => _confirmation[email];
+        public string ResetTokenFor(string email) => _reset[email];
+    }
+
+    private sealed class CapturingLoggerProvider : ILoggerProvider
+    {
+        private readonly ConcurrentQueue<string> _messages = new();
+
+        public string Output => string.Join(Environment.NewLine, _messages);
+
+        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);
+        public void Dispose() { }
+
+        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
+        {
+            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
+            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
+
+            public void Log<TState>(
+                LogLevel logLevel,
+                EventId eventId,
+                TState state,
+                Exception? exception,
+                Func<TState, Exception?, string> formatter)
+            {
+                if (!IsEnabled(logLevel)) return;
+                string message = $"{formatter(state, exception)} {state}";
+                if (exception is not null) message += Environment.NewLine + exception;
+                messages.Enqueue(message);
+            }
+        }
+    }
+}
diff --git a/tests/Integration/Security/SecurityHeadersTests.cs b/tests/Integration/Security/SecurityHeadersTests.cs
new file mode 100644
index 0000000..781c7df
--- /dev/null
+++ b/tests/Integration/Security/SecurityHeadersTests.cs
@@ -0,0 +1,103 @@
+using System.Net;
+using Microsoft.AspNetCore.Hosting;
+using Microsoft.AspNetCore.Mvc.Testing;
+using Microsoft.AspNetCore.TestHost;
+using Microsoft.Extensions.Configuration;
+using Xunit;
+
+namespace Integration.Security;
+
+[Trait("Category", "Security")]
+public sealed class SecurityHeadersTests
+{
+    [Fact]
+    public async Task CorrelationAndSecurityHeadersArePresentOnSuccessErrorAndRedirect()
+    {
+        using var factory = new SecurityApiFactory("Staging", forceHttpsRedirect: true);
+        using HttpClient httpsClient = factory.CreateClient(new WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("https://example.com"),
+            AllowAutoRedirect = false
+        });
+
+        using HttpRequestMessage successRequest = new(HttpMethod.Get, "/api/v1/auth/antiforgery");
+        successRequest.Headers.Add("X-Correlation-ID", "security-success-123");
+        using HttpResponseMessage success = await httpsClient.SendAsync(successRequest);
+        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
+        await AssertCorrelation(success, "security-success-123");
+        AssertSecurityHeaders(success);
+        Assert.Contains("max-age=", success.Headers.GetValues("Strict-Transport-Security").Single());
+
+        using HttpRequestMessage errorRequest = new(HttpMethod.Get, "/api/v1/me");
+        errorRequest.Headers.Add("X-Correlation-ID", "security-error-456");
+        using HttpResponseMessage error = await httpsClient.SendAsync(errorRequest);
+        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
+        await AssertCorrelation(error, "security-error-456");
+        AssertSecurityHeaders(error);
+
+        using HttpClient httpClient = factory.CreateClient(new WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("http://example.com"),
+            AllowAutoRedirect = false
+        });
+        using HttpRequestMessage redirectRequest = new(HttpMethod.Get, "/api/v1/auth/antiforgery");
+        redirectRequest.Headers.Add("X-Correlation-ID", "security-redirect-789");
+        using HttpResponseMessage redirect = await httpClient.SendAsync(redirectRequest);
+        Assert.Equal(HttpStatusCode.TemporaryRedirect, redirect.StatusCode);
+        await AssertCorrelation(redirect, "security-redirect-789");
+        AssertSecurityHeaders(redirect);
+    }
+
+    [Fact]
+    public async Task HstsIsOmittedOnlyInDevelopment()
+    {
+        using var stagingFactory = new SecurityApiFactory("Staging", forceHttpsRedirect: false);
+        using HttpClient stagingClient = stagingFactory.CreateClient(new WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("https://example.com")
+        });
+        using HttpResponseMessage staging = await stagingClient.GetAsync("/api/v1/auth/antiforgery");
+        Assert.True(staging.Headers.Contains("Strict-Transport-Security"));
+
+        using var developmentFactory = new SecurityApiFactory("Development", forceHttpsRedirect: false);
+        using HttpClient developmentClient = developmentFactory.CreateClient(new WebApplicationFactoryClientOptions
+        {
+            BaseAddress = new Uri("https://example.com")
+        });
+        using HttpResponseMessage development = await developmentClient.GetAsync("/api/v1/auth/antiforgery");
+        Assert.False(development.Headers.Contains("Strict-Transport-Security"));
+    }
+
+    private static async Task AssertCorrelation(HttpResponseMessage response, string expected)
+    {
+        Assert.Equal(expected, response.Headers.GetValues("X-Correlation-Id").Single());
+        string body = await response.Content.ReadAsStringAsync();
+        if (body.Contains("correlationId", StringComparison.Ordinal))
+        {
+            using var json = System.Text.Json.JsonDocument.Parse(body);
+            Assert.Equal(expected, json.RootElement.GetProperty("correlationId").GetString());
+        }
+    }
+
+    private static void AssertSecurityHeaders(HttpResponseMessage response)
+    {
+        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
+        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
+    }
+
+    private sealed class SecurityApiFactory(string environment, bool forceHttpsRedirect)
+        : WebApplicationFactory<Program>
+    {
+        protected override void ConfigureWebHost(IWebHostBuilder builder)
+        {
+            builder.UseEnvironment(environment);
+            if (forceHttpsRedirect) builder.UseSetting("https_port", "443");
+            builder.ConfigureAppConfiguration((_, configuration) =>
+                configuration.AddInMemoryCollection(new Dictionary<string, string?>
+                {
+                    ["ConnectionStrings:todo-db"] = "Host=localhost;Database=headers;Username=headers;Password=headers",
+                    ["https_port"] = forceHttpsRedirect ? "443" : null
+                }));
+        }
+    }
+}
