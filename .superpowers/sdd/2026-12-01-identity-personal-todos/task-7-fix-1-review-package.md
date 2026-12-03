Task 7 fix round 1 scoped review
Base staged tree: 63ed52edf6caf9cc7523ca26d9e408df5d9b693d
Head staged tree: 17173328826c78f1e1ca4f1fd50fe3b12f6f23ca

 src/Api/Common/Http/CorrelationIdMiddleware.cs     |  1 +
 tests/Integration/Security/LogLeakTests.cs         | 54 ++++++++++++++++++++--
 tests/Integration/Security/SecurityHeadersTests.cs | 31 +++++++++++++
 3 files changed, 81 insertions(+), 5 deletions(-)

Scoped diff:
diff --git a/src/Api/Common/Http/CorrelationIdMiddleware.cs b/src/Api/Common/Http/CorrelationIdMiddleware.cs
index 8c2af25..17efc25 100644
--- a/src/Api/Common/Http/CorrelationIdMiddleware.cs
+++ b/src/Api/Common/Http/CorrelationIdMiddleware.cs
@@ -2,20 +2,21 @@ namespace Api.Common.Http;
 
 public sealed class CorrelationIdMiddleware(RequestDelegate next)
 {
     public const string ItemKey = "correlationId";
     public const string RequestHeaderName = "X-Correlation-ID";
     public const string ResponseHeaderName = "X-Correlation-Id";
 
     public async Task InvokeAsync(HttpContext context)
     {
         string correlationId = GetCorrelationId(context);
+        context.TraceIdentifier = correlationId;
         context.Items[ItemKey] = correlationId;
         context.Response.OnStarting(() =>
         {
             context.Response.Headers[ResponseHeaderName] = correlationId;
             context.Response.Headers["X-Content-Type-Options"] = "nosniff";
             context.Response.Headers["Referrer-Policy"] = "no-referrer";
             return Task.CompletedTask;
         });
 
         await next(context);
diff --git a/tests/Integration/Security/LogLeakTests.cs b/tests/Integration/Security/LogLeakTests.cs
index 139970e..e880e68 100644
--- a/tests/Integration/Security/LogLeakTests.cs
+++ b/tests/Integration/Security/LogLeakTests.cs
@@ -34,20 +34,37 @@ public sealed class LogLeakTests(PostgresApiFixture fixture) : IAsyncLifetime
         });
     }
 
     public async ValueTask DisposeAsync()
     {
         _client.Dispose();
         await _factory.DisposeAsync();
         _logs.Dispose();
     }
 
+    [Fact]
+    public void CapturingLoggerIncludesScopeAndTraceAndDebugEvents()
+    {
+        using var provider = new CapturingLoggerProvider();
+        ILogger logger = provider.CreateLogger("capture-probe");
+
+        using (logger.BeginScope("scope-probe-value"))
+        {
+            logger.LogTrace("trace-probe-event");
+            logger.LogDebug("debug-probe-event");
+        }
+
+        Assert.Contains("scope-probe-value", provider.Output);
+        Assert.Contains("trace-probe-event", provider.Output);
+        Assert.Contains("debug-probe-event", provider.Output);
+    }
+
     [Fact]
     public async Task IdentityLogsNeverContainEmailPasswordOrIdentityTokens()
     {
         const string email = "private-log-check@example.com";
         const string password = "Secret Password 123";
         const string replacementPassword = "Replacement Secret 123";
 
         using HttpResponseMessage registered = await _client.PostAsJsonAsync("/api/v1/auth/register",
             new { email, password, displayName = "Private" });
         Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
@@ -118,36 +135,63 @@ public sealed class LogLeakTests(PostgresApiFixture fixture) : IAsyncLifetime
             return Task.CompletedTask;
         }
 
         public string ConfirmationTokenFor(string email) => _confirmation[email];
         public string ResetTokenFor(string email) => _reset[email];
     }
 
     private sealed class CapturingLoggerProvider : ILoggerProvider
     {
         private readonly ConcurrentQueue<string> _messages = new();
+        private readonly AsyncLocal<string?> _scope = new();
 
         public string Output => string.Join(Environment.NewLine, _messages);
 
-        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);
+        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages, _scope);
         public void Dispose() { }
 
-        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
+        private sealed class CapturingLogger(
+            ConcurrentQueue<string> messages,
+            AsyncLocal<string?> scope) : ILogger
         {
-            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
-            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
+            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
+            {
+                string? previous = scope.Value;
+                string current = FormatState(state);
+                scope.Value = string.IsNullOrEmpty(previous) ? current : $"{previous} {current}";
+                return new CapturingScope(() => scope.Value = previous);
+            }
+
+            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;
 
             public void Log<TState>(
                 LogLevel logLevel,
                 EventId eventId,
                 TState state,
                 Exception? exception,
                 Func<TState, Exception?, string> formatter)
             {
                 if (!IsEnabled(logLevel)) return;
-                string message = $"{formatter(state, exception)} {state}";
+                string message = $"{scope.Value} {formatter(state, exception)} {FormatState(state)}";
                 if (exception is not null) message += Environment.NewLine + exception;
                 messages.Enqueue(message);
             }
+
+            private static string FormatState<TState>(TState state)
+            {
+                if (state is IEnumerable<KeyValuePair<string, object?>> properties)
+                {
+                    return string.Join(" ", properties.Select(property => $"{property.Key}={property.Value}"));
+                }
+
+                return state?.ToString() ?? string.Empty;
+            }
+        }
+
+        private sealed class CapturingScope(Action dispose) : IDisposable
+        {
+            private Action? _dispose = dispose;
+
+            public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
         }
     }
 }
diff --git a/tests/Integration/Security/SecurityHeadersTests.cs b/tests/Integration/Security/SecurityHeadersTests.cs
index 781c7df..c5c5621 100644
--- a/tests/Integration/Security/SecurityHeadersTests.cs
+++ b/tests/Integration/Security/SecurityHeadersTests.cs
@@ -1,22 +1,53 @@
 using System.Net;
+using Api.Common.Http;
+using Microsoft.AspNetCore.Builder;
 using Microsoft.AspNetCore.Hosting;
+using Microsoft.AspNetCore.Http;
 using Microsoft.AspNetCore.Mvc.Testing;
 using Microsoft.AspNetCore.TestHost;
 using Microsoft.Extensions.Configuration;
 using Xunit;
 
 namespace Integration.Security;
 
 [Trait("Category", "Security")]
 public sealed class SecurityHeadersTests
 {
+    [Fact]
+    public async Task CorrelationIdMatchesTraceIdentifierAndResponseHeader()
+    {
+        const string correlationId = "middleware-test-123";
+        string? traceIdentifier = null;
+        string? itemCorrelationId = null;
+        var builder = WebApplication.CreateBuilder();
+        builder.WebHost.UseTestServer();
+        await using WebApplication app = builder.Build();
+        app.UseMiddleware<CorrelationIdMiddleware>();
+        app.Run(http =>
+        {
+            traceIdentifier = http.TraceIdentifier;
+            itemCorrelationId = http.Items[CorrelationIdMiddleware.ItemKey] as string;
+            return http.Response.WriteAsync("ok");
+        });
+        await app.StartAsync();
+        using HttpClient client = app.GetTestClient();
+        using HttpRequestMessage request = new(HttpMethod.Get, "/");
+        request.Headers.Add(CorrelationIdMiddleware.RequestHeaderName, correlationId);
+
+        using HttpResponseMessage response = await client.SendAsync(request);
+
+        Assert.Equal(correlationId, traceIdentifier);
+        Assert.Equal(correlationId, itemCorrelationId);
+        Assert.Equal(correlationId, response.Headers.GetValues(CorrelationIdMiddleware.ResponseHeaderName).Single());
+    }
+
     [Fact]
     public async Task CorrelationAndSecurityHeadersArePresentOnSuccessErrorAndRedirect()
     {
         using var factory = new SecurityApiFactory("Staging", forceHttpsRedirect: true);
         using HttpClient httpsClient = factory.CreateClient(new WebApplicationFactoryClientOptions
         {
             BaseAddress = new Uri("https://example.com"),
             AllowAutoRedirect = false
         });
 
