Task 8 staged-tree review package
Base staged tree: 39276c6dac15fd769550231ebab85192f6260c55
Head staged tree: 73b95556b7ed7ee7b71c68040699251f81c2e998

 .gitignore                                         |   3 +
 README.md                                          |  68 ++++++++++++
 src/Api/Api.http                                   |  43 +++++++-
 .../Identity/E2EFileIdentityEmailSender.cs         |  29 +++++
 src/Api/Program.cs                                 |  22 +++-
 src/AppHost/AppHost.cs                             |  13 ++-
 tests/E2E/global-teardown.ts                       |   9 ++
 tests/E2E/package-lock.json                        |  91 ++++++++++++++++
 tests/E2E/package.json                             |  13 +++
 tests/E2E/playwright.config.ts                     |  33 ++++++
 tests/E2E/tests/identity-todos.spec.ts             | 117 +++++++++++++++++++++
 tests/E2E/tsconfig.json                            |  14 +++
 12 files changed, 449 insertions(+), 6 deletions(-)

Task 8 full diff:
diff --git a/.gitignore b/.gitignore
index 7282699..9e63346 100644
--- a/.gitignore
+++ b/.gitignore
@@ -421,20 +421,23 @@ Makefile.in
 *.userprefs
 *.usertasks
 config.make
 config.status
 aclocal.m4
 install-sh
 autom4te.cache/
 *.tar.gz
 tarballs/
 test-results/
+tests/E2E/node_modules/
+tests/E2E/test-results/
+tests/E2E/.e2e-capture/
 
 # content below from: https://github.com/github/gitignore/blob/main/Global/macOS.gitignore
 # General
 .DS_Store
 .AppleDouble
 .LSOverride
 
 # Icon must end with two \r
 Icon
 
diff --git a/README.md b/README.md
new file mode 100644
index 0000000..73b2897
--- /dev/null
+++ b/README.md
@@ -0,0 +1,68 @@
+# Personal Todo API
+
+A .NET 11 API for identity and personal todo management. PostgreSQL is used for persistence; Aspire AppHost provisions the local PostgreSQL resource and API project.
+
+## Prerequisites
+
+- .NET SDK 11
+- Node.js and npm
+- Podman with its rootless API socket available for Testcontainers and Aspire
+
+Activate the Podman socket for the current user, then point Docker-compatible clients at it:
+
+```bash
+systemctl --user enable --now podman.socket
+export DOCKER_HOST="unix:///run/user/$(id -u)/podman/podman.sock"
+```
+
+The equivalent socket URL is `unix:///run/user/<uid>/podman/podman.sock`. Use the same `DOCKER_HOST` for Testcontainers tests and AppHost runs.
+
+## Run locally
+
+Start the Aspire AppHost and its PostgreSQL/API resources:
+
+```bash
+DOCKER_HOST="unix:///run/user/$(id -u)/podman/podman.sock" \
+  dotnet run --project src/AppHost/AppHost.csproj
+```
+
+The API's HTTPS endpoint is `https://localhost:7141`. The development certificate must be trusted by local clients. Apply EF Core migrations to a reachable PostgreSQL database before using the API in a non-E2E environment. For example, with a local database matching the design-time defaults:
+
+```bash
+dotnet tool install --global dotnet-ef
+env 'ConnectionStrings__todo-db=Host=localhost;Database=todo;Username=postgres;Password=postgres' \
+  dotnet ef database update \
+  --project src/Api/Api.csproj \
+  --startup-project src/Api/Api.csproj
+```
+
+For AppHost's PostgreSQL resource, use the connection string shown by the Aspire dashboard in place of the local example. The isolated E2E environment applies migrations to its fresh database on API startup.
+
+## API examples
+
+`src/Api/Api.http` contains HTTPS examples for registration, login, current-user lookup, antiforgery tokens, and todo creation. Authenticated mutations require the antiforgery cookie and `X-XSRF-TOKEN` header.
+
+## Playwright API E2E
+
+The Playwright suite exercises registration, email confirmation, login, `/api/v1/me`, and the todo create/update/complete/reopen/delete/restore lifecycle against the Aspire AppHost. It uses API requests only; no browser UI or accessibility checks are required.
+
+```bash
+npm ci --prefix tests/E2E
+npm run typecheck --prefix tests/E2E
+DOCKER_HOST="unix:///run/user/$(id -u)/podman/podman.sock" \
+  npm test --prefix tests/E2E
+```
+
+The runner creates a private, per-run email-capture directory, passes its path to the API through AppHost, and removes it during teardown. The `E2E` API environment is selected only when that capture path is supplied; normal Development and Production use the secret-free logging email sender.
+
+## .NET verification
+
+Testcontainers starts PostgreSQL for the Integration tests, so ensure the rootless Podman socket is active and `DOCKER_HOST` is set:
+
+```bash
+dotnet test tests/Architecture/Architecture.csproj
+DOCKER_HOST="unix:///run/user/$(id -u)/podman/podman.sock" \
+  dotnet test tests/Integration/Integration.csproj
+dotnet test tests/Unit/Unit.csproj
+dotnet build el.todo.slnx --no-restore
+```
diff --git a/src/Api/Api.http b/src/Api/Api.http
index a3b56a0..cbf4c75 100644
--- a/src/Api/Api.http
+++ b/src/Api/Api.http
@@ -1,6 +1,43 @@
-@Api_HostAddress = http://localhost:5228
+@Api_HostAddress = https://localhost:7141
+@Email = todo@example.test
+@Password = change-this-password
 
-GET {{Api_HostAddress}}/openapi/v1.json
+### Register a user
+POST {{Api_HostAddress}}/api/v1/auth/register
+Content-Type: application/json
+
+{
+  "email": "{{Email}}",
+  "password": "{{Password}}",
+  "displayName": "Todo User"
+}
+
+### Login after confirming the email address
+POST {{Api_HostAddress}}/api/v1/auth/login
+Content-Type: application/json
+
+{
+  "email": "{{Email}}",
+  "password": "{{Password}}",
+  "persistent": false
+}
+
+### Current user
+GET {{Api_HostAddress}}/api/v1/me
 Accept: application/json
 
-###
+### Get the antiforgery token and cookie before authenticated mutations
+# @name antiforgery
+GET {{Api_HostAddress}}/api/v1/auth/antiforgery
+Accept: application/json
+
+### Create a todo using the token and cookie returned above
+POST {{Api_HostAddress}}/api/v1/todos
+Content-Type: application/json
+X-XSRF-TOKEN: {{antiforgery.response.body.token}}
+
+{
+  "title": "First todo",
+  "description": "Created through the API",
+  "priority": "Medium"
+}
diff --git a/src/Api/Infrastructure/Identity/E2EFileIdentityEmailSender.cs b/src/Api/Infrastructure/Identity/E2EFileIdentityEmailSender.cs
new file mode 100644
index 0000000..97014bb
--- /dev/null
+++ b/src/Api/Infrastructure/Identity/E2EFileIdentityEmailSender.cs
@@ -0,0 +1,29 @@
+using System.Text.Json;
+using Api.Services.Identity;
+
+namespace Api.Infrastructure.Identity;
+
+public sealed class E2EFileIdentityEmailSender(string path) : IIdentityEmailSender
+{
+    private static readonly SemaphoreSlim WriteLock = new(1, 1);
+
+    public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default) =>
+        WriteAsync("confirmation", email, token, cancellationToken);
+
+    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default) =>
+        WriteAsync("passwordReset", email, token, cancellationToken);
+
+    private async Task WriteAsync(string type, string email, string token, CancellationToken cancellationToken)
+    {
+        await WriteLock.WaitAsync(cancellationToken);
+        try
+        {
+            string record = JsonSerializer.Serialize(new { type, email, token }) + Environment.NewLine;
+            await File.AppendAllTextAsync(path, record, cancellationToken);
+        }
+        finally
+        {
+            WriteLock.Release();
+        }
+    }
+}
diff --git a/src/Api/Program.cs b/src/Api/Program.cs
index f256d73..55e078c 100644
--- a/src/Api/Program.cs
+++ b/src/Api/Program.cs
@@ -33,21 +33,34 @@ builder.Services.ConfigureHttpJsonOptions(options =>
 });
 builder.Services.AddAntiforgery(options =>
 {
     options.HeaderName = "X-XSRF-TOKEN";
 });
 builder.Services.AddHttpContextAccessor();
 builder.Services.AddScoped<ICurrentUser, CurrentUser>();
 builder.Services.AddScoped<ITodoAccess, TodoAccess>();
 builder.Services.AddSingleton<AuthRequestLimiter>();
 builder.Services.AddSingleton(TimeProvider.System);
-builder.Services.AddScoped<IIdentityEmailSender, LoggingIdentityEmailSender>();
+if (builder.Environment.IsEnvironment("E2E"))
+{
+    string? capturePath = builder.Configuration["IdentityEmailCapture:Path"];
+    if (string.IsNullOrWhiteSpace(capturePath))
+    {
+        throw new InvalidOperationException("E2E requires IdentityEmailCapture:Path.");
+    }
+
+    builder.Services.AddScoped<IIdentityEmailSender>(_ => new E2EFileIdentityEmailSender(capturePath));
+}
+else
+{
+    builder.Services.AddScoped<IIdentityEmailSender, LoggingIdentityEmailSender>();
+}
 builder.Services.AddScoped<RegisterUser.Handler>();
 builder.Services.AddScoped<ConfirmEmail.Handler>();
 builder.Services.AddScoped<Login.Handler>();
 builder.Services.AddScoped<RequestPasswordReset.Handler>();
 builder.Services.AddScoped<ResetPassword.Handler>();
 builder.Services.AddScoped<ChangePassword.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.CreateTodo.CreateTodo.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.GetTodos.GetTodos.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.GetTodo.GetTodo.Handler>();
 builder.Services.AddScoped<Api.Features.Todos.UpdateTodo.UpdateTodo.Handler>();
@@ -116,20 +129,27 @@ builder.Services.AddAuthentication(options =>
             }
             session.MarkSeen(now);
             await db.SaveChangesAsync();
         };
     });
 builder.Services.AddAuthorization();
 builder.Services.AddEndpoints();
 
 var app = builder.Build();
 
+if (app.Environment.IsEnvironment("E2E"))
+{
+    await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
+    AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
+    await db.Database.MigrateAsync();
+}
+
 if (app.Environment.IsDevelopment())
 {
     app.MapOpenApi();
 }
 
 app.UseMiddleware<CorrelationIdMiddleware>();
 if (!app.Environment.IsDevelopment())
 {
     app.UseHsts();
 }
diff --git a/src/AppHost/AppHost.cs b/src/AppHost/AppHost.cs
index bfdb9a2..b196c51 100644
--- a/src/AppHost/AppHost.cs
+++ b/src/AppHost/AppHost.cs
@@ -1,8 +1,17 @@
 var builder = DistributedApplication.CreateBuilder(args);
 
 var todoDb = builder.AddPostgres("todo-db");
 
-builder.AddDotnetProject("api", "../Api/Api.csproj")
-    .WithReference(todoDb);
+var api = builder.AddDotnetProject("api", "../Api/Api.csproj")
+    .WithReference(todoDb)
+    .WaitFor(todoDb);
+
+var capturePath = Environment.GetEnvironmentVariable("TODO_E2E_EMAIL_CAPTURE_PATH");
+if (!string.IsNullOrWhiteSpace(capturePath))
+{
+    api.WithEnvironment("IdentityEmailCapture__Path", capturePath)
+        .WithEnvironment("ASPNETCORE_ENVIRONMENT", "E2E")
+        .WithEnvironment("DOTNET_ENVIRONMENT", "E2E");
+}
 
 builder.Build().Run();
diff --git a/tests/E2E/global-teardown.ts b/tests/E2E/global-teardown.ts
new file mode 100644
index 0000000..af94696
--- /dev/null
+++ b/tests/E2E/global-teardown.ts
@@ -0,0 +1,9 @@
+import { rmSync } from "node:fs";
+import { dirname } from "node:path";
+
+export default async function globalTeardown(): Promise<void> {
+  const capturePath = process.env.PLAYWRIGHT_TODO_E2E_EMAIL_CAPTURE_PATH;
+  if (capturePath) {
+    rmSync(dirname(capturePath), { recursive: true, force: true });
+  }
+}
diff --git a/tests/E2E/package-lock.json b/tests/E2E/package-lock.json
new file mode 100644
index 0000000..f56b109
--- /dev/null
+++ b/tests/E2E/package-lock.json
@@ -0,0 +1,91 @@
+{
+  "name": "todo-api-e2e",
+  "lockfileVersion": 3,
+  "requires": true,
+  "packages": {
+    "": {
+      "name": "todo-api-e2e",
+      "devDependencies": {
+        "@playwright/test": "^1.58.0",
+        "@types/node": "^22.19.0",
+        "typescript": "^5.9.3"
+      }
+    },
+    "node_modules/@playwright/test": {
+      "version": "1.65.1",
+      "resolved": "https://registry.npmjs.org/@playwright/test/-/test-1.65.1.tgz",
+      "integrity": "sha512-y+NCIRm2LvY4slUVWvGh1nujJ8RF/hEisIsq2mtUPgdQC4L701bq5hZGMhrpeXjACvwvO9tj5dJqhvM6TP9lbw==",
+      "dev": true,
+      "license": "Apache-2.0",
+      "dependencies": {
+        "playwright": "1.65.1"
+      },
+      "bin": {
+        "playwright": "cli.js"
+      },
+      "engines": {
+        "node": ">=20"
+      }
+    },
+    "node_modules/@types/node": {
+      "version": "22.20.7",
+      "resolved": "https://registry.npmjs.org/@types/node/-/node-22.20.7.tgz",
+      "integrity": "sha512-F/Mcc4pD3YwXQCG50hb8BjB5RmrOere6hge7n2XHf0V8tpkZOVEjwYv9Ql7n0MpMn8Bv7+q12P9w6UHsBm0Sfw==",
+      "dev": true,
+      "license": "MIT",
+      "dependencies": {
+        "undici-types": "~6.21.0"
+      }
+    },
+    "node_modules/playwright": {
+      "version": "1.65.1",
+      "resolved": "https://registry.npmjs.org/playwright/-/playwright-1.65.1.tgz",
+      "integrity": "sha512-vJ1FuoOrNwOKHUIVEvSt3jT1L+wjjDpwhwIstKtfvTh8XIG4FG4bIFuvNdMxi81LGfAhUgUZleVFaOLY4RIUUw==",
+      "dev": true,
+      "license": "Apache-2.0",
+      "dependencies": {
+        "playwright-core": "1.65.1"
+      },
+      "bin": {
+        "playwright": "cli.js"
+      },
+      "engines": {
+        "node": ">=20"
+      }
+    },
+    "node_modules/playwright-core": {
+      "version": "1.65.1",
+      "resolved": "https://registry.npmjs.org/playwright-core/-/playwright-core-1.65.1.tgz",
+      "integrity": "sha512-hqPpz7blSMPxWVdoeE1yiBSzXsKiVOd2k+kjCvmUywD2GPO2Dd9HfcWnq9NN0GHbNZDFgZ9JfBFr+X5/BLo0qw==",
+      "dev": true,
+      "license": "Apache-2.0",
+      "bin": {
+        "playwright-core": "cli.js"
+      },
+      "engines": {
+        "node": ">=20"
+      }
+    },
+    "node_modules/typescript": {
+      "version": "5.9.3",
+      "resolved": "https://registry.npmjs.org/typescript/-/typescript-5.9.3.tgz",
+      "integrity": "sha512-jl1vZzPDinLr9eUt3J/t7V6FgNEw9QjvBPdysz9KfQDD41fQrC2Y4vKQdiaUpFT4bXlb1RHhLpp8wtm6M5TgSw==",
+      "dev": true,
+      "license": "Apache-2.0",
+      "bin": {
+        "tsc": "bin/tsc",
+        "tsserver": "bin/tsserver"
+      },
+      "engines": {
+        "node": ">=14.17"
+      }
+    },
+    "node_modules/undici-types": {
+      "version": "6.21.0",
+      "resolved": "https://registry.npmjs.org/undici-types/-/undici-types-6.21.0.tgz",
+      "integrity": "sha512-iwDZqg0QAGrg9Rav5H4n0M64c3mkR59cJ6wQp+7C4nI0gsmExaedaYLNO44eT4AtBBwjbTiGPMlt2Md0T9H9JQ==",
+      "dev": true,
+      "license": "MIT"
+    }
+  }
+}
diff --git a/tests/E2E/package.json b/tests/E2E/package.json
new file mode 100644
index 0000000..a8f2a68
--- /dev/null
+++ b/tests/E2E/package.json
@@ -0,0 +1,13 @@
+{
+  "name": "todo-api-e2e",
+  "private": true,
+  "scripts": {
+    "test": "playwright test",
+    "typecheck": "tsc --noEmit"
+  },
+  "devDependencies": {
+    "@playwright/test": "^1.58.0",
+    "@types/node": "^22.19.0",
+    "typescript": "^5.9.3"
+  }
+}
diff --git a/tests/E2E/playwright.config.ts b/tests/E2E/playwright.config.ts
new file mode 100644
index 0000000..7a24ac0
--- /dev/null
+++ b/tests/E2E/playwright.config.ts
@@ -0,0 +1,33 @@
+import { randomUUID } from "node:crypto";
+import { chmodSync, mkdirSync, writeFileSync } from "node:fs";
+import { join, resolve } from "node:path";
+import { defineConfig } from "@playwright/test";
+
+let capturePath = process.env.PLAYWRIGHT_TODO_E2E_EMAIL_CAPTURE_PATH;
+if (!capturePath) {
+  const captureDirectory = resolve(".e2e-capture", randomUUID());
+  mkdirSync(captureDirectory, { recursive: true, mode: 0o700 });
+  chmodSync(captureDirectory, 0o700);
+  capturePath = join(captureDirectory, "emails.jsonl");
+  writeFileSync(capturePath, "", { mode: 0o600 });
+  process.env.PLAYWRIGHT_TODO_E2E_EMAIL_CAPTURE_PATH = capturePath;
+}
+process.env.TODO_E2E_EMAIL_CAPTURE_PATH = capturePath;
+
+export default defineConfig({
+  testDir: "./tests",
+  fullyParallel: false,
+  reporter: "list",
+  use: {
+    baseURL: "https://localhost:7141",
+    ignoreHTTPSErrors: true,
+  },
+  webServer: {
+    command: "dotnet run --project ../../src/AppHost/AppHost.csproj --no-launch-profile",
+    url: "https://localhost:7141/api/v1/auth/antiforgery",
+    ignoreHTTPSErrors: true,
+    timeout: 180_000,
+    reuseExistingServer: false,
+  },
+  globalTeardown: "./global-teardown.ts",
+});
diff --git a/tests/E2E/tests/identity-todos.spec.ts b/tests/E2E/tests/identity-todos.spec.ts
new file mode 100644
index 0000000..2284f32
--- /dev/null
+++ b/tests/E2E/tests/identity-todos.spec.ts
@@ -0,0 +1,117 @@
+import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
+import { randomUUID } from "node:crypto";
+import { readFile } from "node:fs/promises";
+
+interface CapturedEmail {
+  type: "confirmation" | "passwordReset";
+  email: string;
+  token: string;
+}
+
+interface TodoResponse {
+  id: string;
+  title: string;
+  status: string;
+  version: number;
+}
+
+async function assertStatus(response: APIResponse, expected: number): Promise<void> {
+  const body = await response.text();
+  expect(response.status(), body).toBe(expected);
+}
+
+async function mutationHeaders(request: APIRequestContext, token: string): Promise<Record<string, string>> {
+  const state = await request.storageState();
+  return {
+    Cookie: state.cookies.map(({ name, value }) => `${name}=${value}`).join("; "),
+    "X-XSRF-TOKEN": token,
+  };
+}
+
+test("registers and confirms a user, then exercises the personal todo lifecycle", async ({ request }) => {
+  const email = `e2e-${randomUUID()}@example.test`;
+  const password = "E2E-Passphrase-123";
+  const registration = await request.post("/api/v1/auth/register", {
+    data: { email, password, displayName: "E2E User" },
+  });
+  await assertStatus(registration, 201);
+  const { userId } = await registration.json() as { userId: string };
+
+  const capturePath = process.env.TODO_E2E_EMAIL_CAPTURE_PATH;
+  expect(capturePath).toBeTruthy();
+  const records = (await readFile(capturePath!, "utf8"))
+    .trim()
+    .split("\n")
+    .filter(Boolean)
+    .map(line => JSON.parse(line) as CapturedEmail);
+  expect(records).toHaveLength(1);
+  const [confirmation] = records;
+  expect(confirmation).toMatchObject({ type: "confirmation", email });
+  expect(confirmation.token).toBeTruthy();
+
+  const confirmed = await request.post("/api/v1/auth/confirm-email", {
+    data: { userId, token: confirmation.token },
+  });
+  await assertStatus(confirmed, 204);
+
+  const login = await request.post("/api/v1/auth/login", {
+    data: { email, password, persistent: false },
+  });
+  await assertStatus(login, 200);
+
+  const currentUser = await request.get("/api/v1/me");
+  await assertStatus(currentUser, 200);
+  expect(await currentUser.json()).toMatchObject({
+    email,
+    displayName: "E2E User",
+    emailConfirmed: true,
+    status: "Active",
+  });
+
+  const antiforgery = await request.get("/api/v1/auth/antiforgery");
+  await assertStatus(antiforgery, 200);
+  const { token } = await antiforgery.json() as { token: string };
+  expect(token).toBeTruthy();
+
+  const create = await request.post("/api/v1/todos", {
+    headers: await mutationHeaders(request, token),
+    data: { title: "First title", description: "Created by E2E", priority: "High" },
+  });
+  await assertStatus(create, 201);
+  const todo = await create.json() as TodoResponse;
+  expect(todo).toMatchObject({ title: "First title", status: "Pending" });
+
+  const update = await request.patch(`/api/v1/todos/${todo.id}`, {
+    headers: {
+      ...(await mutationHeaders(request, token)),
+      "If-Match": `W/"${todo.version}"`,
+    },
+    data: { title: "Updated title" },
+  });
+  await assertStatus(update, 200);
+  const updated = await update.json() as TodoResponse;
+  expect(updated.title).toBe("Updated title");
+
+  const complete = await request.post(`/api/v1/todos/${todo.id}/complete`, {
+    headers: await mutationHeaders(request, token),
+  });
+  await assertStatus(complete, 200);
+  expect(await complete.json()).toMatchObject({ status: "Completed" });
+
+  const reopen = await request.post(`/api/v1/todos/${todo.id}/reopen`, {
+    headers: await mutationHeaders(request, token),
+  });
+  await assertStatus(reopen, 200);
+  expect(await reopen.json()).toMatchObject({ status: "Pending" });
+
+  const remove = await request.delete(`/api/v1/todos/${todo.id}`, {
+    headers: await mutationHeaders(request, token),
+  });
+  await assertStatus(remove, 204);
+
+  const restore = await request.post(`/api/v1/todos/${todo.id}/restore`, {
+    headers: await mutationHeaders(request, token),
+  });
+  await assertStatus(restore, 200);
+  expect(await restore.json()).toMatchObject({ id: todo.id, status: "Pending" });
+});
diff --git a/tests/E2E/tsconfig.json b/tests/E2E/tsconfig.json
new file mode 100644
index 0000000..40f4b45
--- /dev/null
+++ b/tests/E2E/tsconfig.json
@@ -0,0 +1,14 @@
+{
+  "compilerOptions": {
+    "target": "ES2022",
+    "module": "NodeNext",
+    "moduleResolution": "NodeNext",
+    "strict": true,
+    "noEmit": true,
+    "esModuleInterop": true,
+    "forceConsistentCasingInFileNames": true,
+    "skipLibCheck": true,
+    "types": ["node"]
+  },
+  "include": ["playwright.config.ts", "tests/**/*.ts"]
+}
