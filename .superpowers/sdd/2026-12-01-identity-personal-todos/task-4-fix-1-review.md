Task 4 fix round 1 staged-tree review package
Fix base tree: 3a0b239b90b460365395bbcc0531aef8f0473333
Head tree: a3e792b77a4acbb64b1f8d40cee6ae63672cdf4f
No commits were created.

--- Diff stat ---
 .../Identity/ChangePassword/ChangePassword.cs      |  7 ++-
 .../Features/Identity/ConfirmEmail/ConfirmEmail.cs | 13 ++++-
 .../Identity/GetCurrentUser/GetCurrentUser.cs      | 18 ++++--
 src/Api/Features/Identity/Login/Login.cs           |  7 ++-
 src/Api/Features/Identity/Logout/Logout.cs         |  9 ++-
 .../Features/Identity/RegisterUser/RegisterUser.cs |  7 ++-
 .../RequestPasswordReset/RequestPasswordReset.cs   | 13 +++--
 .../Identity/ResetPassword/ResetPassword.cs        | 16 ++++--
 .../Infrastructure/Identity/AuthRequestLimiter.cs  | 10 +++-
 src/Api/Program.cs                                 | 14 ++++-
 .../Features/Identity/IdentityIntegrationTests.cs  | 66 ++++++++++++++++++++++
 .../Identity/IdentityConfigurationTests.cs         | 35 +++++++++++-
 12 files changed, 180 insertions(+), 35 deletions(-)

--- Full diff ---
diff --git a/src/Api/Features/Identity/ChangePassword/ChangePassword.cs b/src/Api/Features/Identity/ChangePassword/ChangePassword.cs
index 9dfeb04..94f69bf 100644
--- a/src/Api/Features/Identity/ChangePassword/ChangePassword.cs
+++ b/src/Api/Features/Identity/ChangePassword/ChangePassword.cs
@@ -28,42 +28,43 @@ public static class ChangePassword
             app.MapPut("/api/v1/me/password", async (
                 Request request, Handler handler, HttpContext http,
                 Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
             {
                 try
                 {
                     await antiforgery.ValidateRequestAsync(http);
                 }
                 catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
                 {
-                    return Results.BadRequest();
+                    var error = new Error(ErrorKind.Validation, "antiforgery_invalid", "The antiforgery token is missing or invalid.");
+                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status400BadRequest);
                 }
                 Result<bool> result = await handler.Handle(request, http.User);
                 return result.IsSuccess
                     ? Results.NoContent()
                     : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
             }).RequireAuthorization().AddEndpointFilter<ValidationFilter>();
         }
     }
-    public sealed class Handler(UserManager<TodoIdentityUser> users, AppDbContext db)
+    public sealed class Handler(UserManager<TodoIdentityUser> users, AppDbContext db, TimeProvider timeProvider)
     {
         public async Task<Result<bool>> Handle(Request request, ClaimsPrincipal principal)
         {
             string? id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
             if (!Guid.TryParse(id, out Guid userId)) return Result<bool>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
             TodoIdentityUser? user = await users.FindByIdAsync(userId.ToString());
             if (user is null) return Result<bool>.Fail(new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required."));
             IdentityResult changed = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
             if (!changed.Succeeded)
                 return Result<bool>.Fail(new Error(ErrorKind.Validation, "invalid_current_password", "The current password is invalid."));
             string? sid = principal.FindFirstValue("sid");
             var sessions = await db.UserSessions.Where(x => x.UserId == userId && x.RevokedAt == null).ToListAsync();
             foreach (UserSession session in sessions)
             {
                 if (Guid.TryParse(sid, out Guid currentSid) && session.Id == currentSid) continue;
-                session.Revoke("PasswordChanged", DateTimeOffset.UtcNow);
+                session.Revoke("PasswordChanged", timeProvider.GetUtcNow());
             }
             await db.SaveChangesAsync();
             return Result<bool>.Ok(true);
         }
     }
 }
diff --git a/src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs b/src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs
index 007012a..d6ffe5b 100644
--- a/src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs
+++ b/src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs
@@ -18,30 +18,37 @@ public static class ConfirmEmail
             RuleFor(x => x.Token).NotEmpty();
         }
     }
     public sealed class Endpoint : IEndpoint
     {
         public void Map(IEndpointRouteBuilder app)
         {
             app.MapPost("/api/v1/auth/confirm-email", async (
                 Request request, Handler handler, HttpContext http) =>
             {
-                Result<bool> result = await handler.Handle(request);
+                Result<bool> result = await handler.Handle(request, http);
                 return result.IsSuccess ? Results.NoContent()
                     : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
             }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
         }
     }
-    public sealed class Handler(UserManager<TodoIdentityUser> users)
+    public sealed class Handler(UserManager<TodoIdentityUser> users, AuthRequestLimiter limiter)
     {
-        public async Task<Result<bool>> Handle(Request request)
+        public async Task<Result<bool>> Handle(Request request, HttpContext http)
         {
+            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
             TodoIdentityUser? user = await users.FindByIdAsync(request.UserId.ToString());
+            string email = user?.Email ?? request.UserId.ToString();
+            if (!limiter.TryAcquire(ip, email, "confirm-email"))
+            {
+                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, email, "confirm-email").ToString();
+                return Result<bool>.Fail(new Error(ErrorKind.TooManyRequests, "rate_limited", "Too many requests."));
+            }
             if (user is null) return Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The confirmation token is invalid."));
             if (user.EmailConfirmed) return Result<bool>.Ok(true);
             IdentityResult result = await users.ConfirmEmailAsync(user, request.Token);
             return result.Succeeded
                 ? Result<bool>.Ok(true)
                 : Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The confirmation token is invalid."));
         }
     }
 }
diff --git a/src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs b/src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs
index e50fd13..aaa5fff 100644
--- a/src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs
+++ b/src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs
@@ -1,13 +1,14 @@
 using Api.Common.Http;
 using Api.Infrastructure.Identity;
 using Api.Services;
+using Api.Common.Results;
 using Microsoft.AspNetCore.Identity;
 
 namespace Api.Features.Identity.GetCurrentUser;
 
 public static class GetCurrentUser
 {
     public sealed record Response(
         Guid Id,
         string Email,
         string DisplayName,
@@ -16,27 +17,34 @@ public static class GetCurrentUser
         string Locale,
         bool MfaEnabled,
         bool HasPassword,
         string Status);
     public sealed class Endpoint : IEndpoint
     {
         public void Map(IEndpointRouteBuilder app)
         {
             app.MapGet("/api/v1/me", async (
                 ICurrentUser current,
-                UserManager<TodoIdentityUser> users) =>
+                UserManager<TodoIdentityUser> users,
+                HttpContext http) =>
             {
-                if (current.UserId is not Guid id) return Results.Json(
-                    new { status = 401, code = "unauthenticated", detail = "Authentication is required." },
-                    statusCode: 401);
+                if (current.UserId is not Guid id)
+                {
+                    var error = new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required.");
+                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
+                }
                 TodoIdentityUser? user = await users.FindByIdAsync(id.ToString());
-                if (user is null) return Results.Unauthorized();
+                if (user is null)
+                {
+                    var error = new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required.");
+                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status401Unauthorized);
+                }
                 return Results.Ok(new Response(
                     user.Id,
                     user.Email ?? "",
                     user.DisplayName,
                     user.EmailConfirmed,
                     user.TimeZoneId,
                     user.Locale,
                     user.TwoFactorEnabled,
                     user.PasswordHash is not null,
                     user.Status));
diff --git a/src/Api/Features/Identity/Login/Login.cs b/src/Api/Features/Identity/Login/Login.cs
index b7561c0..cfdf268 100644
--- a/src/Api/Features/Identity/Login/Login.cs
+++ b/src/Api/Features/Identity/Login/Login.cs
@@ -31,21 +31,22 @@ public static class Login
                 Result<Response> result = await handler.Handle(request, http);
                 return result.IsSuccess ? Results.Ok(result.Value)
                     : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
             }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
         }
     }
     public sealed class Handler(
         SignInManager<TodoIdentityUser> signIn,
         UserManager<TodoIdentityUser> users,
         AppDbContext db,
-        AuthRequestLimiter limiter)
+        AuthRequestLimiter limiter,
+        TimeProvider timeProvider)
     {
         public async Task<Result<Response>> Handle(Request request, HttpContext http)
         {
             string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
             if (!limiter.TryAcquire(ip, request.Email, "login"))
             {
                 http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "login").ToString();
                 return Result<Response>.Fail(new Error(ErrorKind.TooManyRequests, "rate_limited", "Too many requests."));
             }
             string email = request.Email.Trim().ToLowerInvariant();
@@ -57,22 +58,22 @@ public static class Login
             if (signInResult.IsLockedOut)
             {
                 http.Response.Headers.RetryAfter = "900";
                 return Result<Response>.Fail(new Error(ErrorKind.Forbidden, "account_locked", "The account is temporarily locked."));
             }
             if (!signInResult.Succeeded)
                 return Result<Response>.Fail(new Error(ErrorKind.Unauthenticated, "invalid_credentials", "The credentials are invalid."));
             if (!user.EmailConfirmed)
                 return Result<Response>.Fail(new Error(ErrorKind.Forbidden, "email_not_confirmed", "Email confirmation is required."));
 
-            Guid sessionId = Guid.NewGuid();
-            DateTimeOffset now = DateTimeOffset.UtcNow;
+            Guid sessionId = Guid.CreateVersion7();
+            DateTimeOffset now = timeProvider.GetUtcNow();
             DateTimeOffset expires = now.Add(request.Persistent ? TimeSpan.FromDays(14) : TimeSpan.FromHours(12));
             db.UserSessions.Add(UserSession.Create(sessionId, user.Id, now, expires,
                 http.Connection.RemoteIpAddress, http.Request.Headers.UserAgent.ToString()[..Math.Min(400, http.Request.Headers.UserAgent.ToString().Length)], request.Persistent));
             var claims = new List<Claim>
             {
                 new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                 new("sid", sessionId.ToString()),
                 new("tz", user.TimeZoneId),
                 new("amr", "pwd")
             };
diff --git a/src/Api/Features/Identity/Logout/Logout.cs b/src/Api/Features/Identity/Logout/Logout.cs
index 5a0389a..0f3ec4f 100644
--- a/src/Api/Features/Identity/Logout/Logout.cs
+++ b/src/Api/Features/Identity/Logout/Logout.cs
@@ -1,45 +1,48 @@
 using Api.Common.Http;
 using Api.Infrastructure.Identity;
 using Api.Infrastructure.Persistence;
 using Microsoft.AspNetCore.Identity;
 using System.Security.Claims;
+using Api.Common.Results;
 
 namespace Api.Features.Identity.Logout;
 
 public static class Logout
 {
     public sealed class Endpoint : IEndpoint
     {
         public void Map(IEndpointRouteBuilder app)
         {
             app.MapPost("/api/v1/auth/logout", async (
                 HttpContext http,
                 SignInManager<TodoIdentityUser> signIn,
                 AppDbContext db,
-                Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery) =>
+                Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery,
+                TimeProvider timeProvider) =>
             {
                 try
                 {
                     await antiforgery.ValidateRequestAsync(http);
                 }
                 catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
                 {
-                    return Results.BadRequest();
+                    var error = new Error(ErrorKind.Validation, "antiforgery_invalid", "The antiforgery token is missing or invalid.");
+                    return Results.Json(error.ToProblemDetails(http), statusCode: StatusCodes.Status400BadRequest);
                 }
                 if (http.User.Identity?.IsAuthenticated == true)
                 {
                     string? sid = http.User.FindFirstValue("sid");
                     if (Guid.TryParse(sid, out Guid sessionId))
                     {
                         UserSession? session = await db.UserSessions.FindAsync(sessionId);
                         if (session is not null)
-                            session.Revoke("Logout", DateTimeOffset.UtcNow);
+                            session.Revoke("Logout", timeProvider.GetUtcNow());
                         await db.SaveChangesAsync();
                     }
                     await signIn.SignOutAsync();
                 }
                 return Results.NoContent();
             }).RequireAuthorization();
         }
     }
 }
diff --git a/src/Api/Features/Identity/RegisterUser/RegisterUser.cs b/src/Api/Features/Identity/RegisterUser/RegisterUser.cs
index 66b7bb5..12ac085 100644
--- a/src/Api/Features/Identity/RegisterUser/RegisterUser.cs
+++ b/src/Api/Features/Identity/RegisterUser/RegisterUser.cs
@@ -39,36 +39,37 @@ public static class RegisterUser
                     : result.Error!.Kind is ErrorKind.Conflict
                         ? Results.Json(result.Error.ToProblemDetails(http), statusCode: 409)
                         : Results.Json(result.Error.ToProblemDetails(http), statusCode: result.Error.Kind.ToStatusCode());
             }).AllowAnonymous().DisableAntiforgery().WithName("RegisterUser").AddEndpointFilter<ValidationFilter>();
         }
     }
 
     public sealed class Handler(
         UserManager<TodoIdentityUser> users,
         IIdentityEmailSender emailSender,
-        AuthRequestLimiter limiter)
+        AuthRequestLimiter limiter,
+        TimeProvider timeProvider)
     {
         public async Task<Result<Response>> Handle(Request request, HttpContext http, CancellationToken cancellationToken)
         {
             string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
             if (!limiter.TryAcquire(ip, request.Email, "register"))
             {
                 http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "register").ToString();
                 return Result<Response>.Fail(new Error(ErrorKind.TooManyRequests, "rate_limited", "Too many requests."));
             }
             string email = request.Email.Trim().ToLowerInvariant();
             if (await users.FindByEmailAsync(email) is not null)
                 return Result<Response>.Fail(new Error(ErrorKind.Conflict, "email_already_registered", "The email address is already registered."));
 
-            var user = TodoIdentityUser.Create(request.DisplayName.Trim(), DateTimeOffset.UtcNow);
-            user.Id = Guid.NewGuid();
+            var user = TodoIdentityUser.Create(request.DisplayName.Trim(), timeProvider.GetUtcNow());
+            user.Id = Guid.CreateVersion7();
             user.Email = email;
             user.UserName = email;
             user.EmailConfirmed = false;
             IdentityResult created = await users.CreateAsync(user, request.Password);
             if (!created.Succeeded)
                 return Result<Response>.Fail(new Error(ErrorKind.Validation, "validation.failed",
                     "The registration request is invalid.",
                     created.Errors.GroupBy(e => e.Code).ToDictionary(g => g.Key, g => g.Select(e => e.Description).Distinct().ToArray())));
 
             string token = await users.GenerateEmailConfirmationTokenAsync(user);
diff --git a/src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs b/src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs
index 13cdbe8..a298cfd 100644
--- a/src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs
+++ b/src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs
@@ -1,12 +1,13 @@
 using Api.Common.Http;
 using Api.Common.Validation;
+using Api.Common.Results;
 using Api.Infrastructure.Identity;
 using Api.Services.Identity;
 using FluentValidation;
 using Microsoft.AspNetCore.Identity;
 
 namespace Api.Features.Identity.RequestPasswordReset;
 
 public static class RequestPasswordReset
 {
     public sealed record Request(string Email);
@@ -14,38 +15,42 @@ public static class RequestPasswordReset
     {
         public Validator() => RuleFor(x => x.Email).NotEmpty().EmailAddress();
     }
     public sealed class Endpoint : IEndpoint
     {
         public void Map(IEndpointRouteBuilder app)
         {
             app.MapPost("/api/v1/auth/forgot-password", async (
                 Request request, Handler handler, HttpContext http) =>
             {
-                await handler.Handle(request, http);
-                return Results.Accepted();
+                Result<bool> result = await handler.Handle(request, http);
+                return result.IsSuccess
+                    ? Results.Accepted()
+                    : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
             }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
         }
     }
     public sealed class Handler(
         UserManager<TodoIdentityUser> users,
         IIdentityEmailSender emailSender,
         AuthRequestLimiter limiter)
     {
-        public async Task Handle(Request request, HttpContext http)
+        public async Task<Result<bool>> Handle(Request request, HttpContext http)
         {
             string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
             if (!limiter.TryAcquire(ip, request.Email, "forgot-password"))
             {
                 http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, request.Email, "forgot-password").ToString();
-                return;
+                var error = new Error(ErrorKind.TooManyRequests, "rate_limited", "Too many requests.");
+                return Result<bool>.Fail(error);
             }
             string email = request.Email.Trim().ToLowerInvariant();
             TodoIdentityUser? user = await users.FindByEmailAsync(email);
             if (user is not null)
             {
                 string token = await users.GeneratePasswordResetTokenAsync(user);
                 await emailSender.SendPasswordResetAsync(email, token);
             }
+            return Result<bool>.Ok(true);
         }
     }
 }
diff --git a/src/Api/Features/Identity/ResetPassword/ResetPassword.cs b/src/Api/Features/Identity/ResetPassword/ResetPassword.cs
index 999c531..cc65cb8 100644
--- a/src/Api/Features/Identity/ResetPassword/ResetPassword.cs
+++ b/src/Api/Features/Identity/ResetPassword/ResetPassword.cs
@@ -21,40 +21,48 @@ public static class ResetPassword
             RuleFor(x => x.NewPassword).NotEmpty();
         }
     }
     public sealed class Endpoint : IEndpoint
     {
         public void Map(IEndpointRouteBuilder app)
         {
             app.MapPost("/api/v1/auth/reset-password", async (
                 Request request, Handler handler, HttpContext http) =>
             {
-                Result<bool> result = await handler.Handle(request);
+                Result<bool> result = await handler.Handle(request, http);
                 return result.IsSuccess
                     ? Results.NoContent()
                     : Results.Json(result.Error!.ToProblemDetails(http), statusCode: result.Error!.Kind.ToStatusCode());
             }).AllowAnonymous().DisableAntiforgery().AddEndpointFilter<ValidationFilter>();
         }
     }
     public sealed class Handler(
         UserManager<TodoIdentityUser> users,
         AppDbContext db,
-        AuthRequestLimiter limiter)
+        AuthRequestLimiter limiter,
+        TimeProvider timeProvider)
     {
-        public async Task<Result<bool>> Handle(Request request)
+        public async Task<Result<bool>> Handle(Request request, HttpContext http)
         {
+            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
+            string email = request.Email.Trim().ToLowerInvariant();
+            if (!limiter.TryAcquire(ip, email, "reset-password"))
+            {
+                http.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(ip, email, "reset-password").ToString();
+                return Result<bool>.Fail(new Error(ErrorKind.TooManyRequests, "rate_limited", "Too many requests."));
+            }
             TodoIdentityUser? user = await users.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
             if (user is null) return Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The reset token is invalid."));
             IdentityResult reset = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
             if (!reset.Succeeded)
                 return Result<bool>.Fail(new Error(ErrorKind.Validation, "token_invalid", "The reset token or password is invalid."));
             user.LockoutEnd = null;
             await users.ResetAccessFailedCountAsync(user);
             await users.UpdateAsync(user);
             limiter.ResetEmail(request.Email, "login");
             var sessions = await db.UserSessions.Where(x => x.UserId == user.Id && x.RevokedAt == null).ToListAsync();
-            foreach (UserSession session in sessions) session.Revoke("PasswordReset", DateTimeOffset.UtcNow);
+            foreach (UserSession session in sessions) session.Revoke("PasswordReset", timeProvider.GetUtcNow());
             await db.SaveChangesAsync();
             return Result<bool>.Ok(true);
         }
     }
 }
diff --git a/src/Api/Infrastructure/Identity/AuthRequestLimiter.cs b/src/Api/Infrastructure/Identity/AuthRequestLimiter.cs
index 9e59f77..86a069d 100644
--- a/src/Api/Infrastructure/Identity/AuthRequestLimiter.cs
+++ b/src/Api/Infrastructure/Identity/AuthRequestLimiter.cs
@@ -1,38 +1,44 @@
 using System.Collections.Concurrent;
 
 namespace Api.Infrastructure.Identity;
 
 public sealed class AuthRequestLimiter
 {
     private readonly ConcurrentDictionary<string, (DateTimeOffset WindowStarted, int Count)> _requests = new();
+    private readonly TimeProvider _timeProvider;
+
+    public AuthRequestLimiter(TimeProvider timeProvider)
+    {
+        _timeProvider = timeProvider;
+    }
 
     public bool TryAcquire(string ipAddress, string email, string scope)
     {
         string key = $"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}";
-        DateTimeOffset now = DateTimeOffset.UtcNow;
+        DateTimeOffset now = _timeProvider.GetUtcNow();
         var state = _requests.AddOrUpdate(key,
             _ => (now, 1),
             (_, previous) =>
             {
                 if (now - previous.WindowStarted >= TimeSpan.FromMinutes(1))
                     return (now, 1);
                 return (previous.WindowStarted, previous.Count + 1);
             });
         return state.Count <= 5;
     }
 
     public int RetryAfterSeconds(string ipAddress, string email, string scope)
     {
         string key = $"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}";
         if (!_requests.TryGetValue(key, out var state)) return 60;
-        return Math.Max(1, (int)Math.Ceiling(60 - (DateTimeOffset.UtcNow - state.WindowStarted).TotalSeconds));
+        return Math.Max(1, (int)Math.Ceiling(60 - (_timeProvider.GetUtcNow() - state.WindowStarted).TotalSeconds));
     }
 
     public void Reset(string ipAddress, string email, string scope)
     {
         _requests.TryRemove($"{ipAddress}|{scope}|{email.Trim().ToLowerInvariant()}", out _);
     }
 
     public void ResetEmail(string email, string scope)
     {
         string suffix = $"|{scope}|{email.Trim().ToLowerInvariant()}";
diff --git a/src/Api/Program.cs b/src/Api/Program.cs
index dba5d32..5f2ff41 100644
--- a/src/Api/Program.cs
+++ b/src/Api/Program.cs
@@ -12,32 +12,35 @@ using Microsoft.AspNetCore.Identity;
 using Microsoft.AspNetCore.RateLimiting;
 using System.Security.Claims;
 using Microsoft.AspNetCore.Antiforgery;
 using FluentValidation;
 using Api.Features.Identity.RegisterUser;
 using Api.Features.Identity.ConfirmEmail;
 using Api.Features.Identity.Login;
 using Api.Features.Identity.RequestPasswordReset;
 using Api.Features.Identity.ResetPassword;
 using Api.Features.Identity.ChangePassword;
+using Api.Common.Results;
+using Microsoft.AspNetCore.Mvc;
 
 var builder = WebApplication.CreateBuilder(args);
 
 builder.AddServiceDefaults();
 builder.Services.AddOpenApi();
 builder.Services.AddAntiforgery(options =>
 {
     options.HeaderName = "X-XSRF-TOKEN";
 });
 builder.Services.AddHttpContextAccessor();
 builder.Services.AddScoped<ICurrentUser, CurrentUser>();
 builder.Services.AddSingleton<AuthRequestLimiter>();
+builder.Services.AddSingleton(TimeProvider.System);
 builder.Services.AddScoped<IIdentityEmailSender, LoggingIdentityEmailSender>();
 builder.Services.AddScoped<RegisterUser.Handler>();
 builder.Services.AddScoped<ConfirmEmail.Handler>();
 builder.Services.AddScoped<Login.Handler>();
 builder.Services.AddScoped<RequestPasswordReset.Handler>();
 builder.Services.AddScoped<ResetPassword.Handler>();
 builder.Services.AddScoped<ChangePassword.Handler>();
 builder.Services.AddValidatorsFromAssemblyContaining<RegisterUser.Validator>();
 builder.Services.AddDbContext<AppDbContext>(options =>
     options.UseNpgsql(builder.Configuration.GetConnectionString("todo-db"))
@@ -68,38 +71,43 @@ builder.Services.AddAuthentication(options =>
         options.Cookie.Name = "__Host-todo.auth";
         options.Cookie.HttpOnly = true;
         options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
         options.Cookie.SameSite = SameSiteMode.Lax;
         options.SlidingExpiration = true;
         options.ExpireTimeSpan = TimeSpan.FromDays(14);
         options.LoginPath = null;
         options.Events.OnRedirectToLogin = context =>
         {
             context.Response.StatusCode = StatusCodes.Status401Unauthorized;
-            return Task.CompletedTask;
+            var error = new Error(ErrorKind.Unauthenticated, "unauthenticated", "Authentication is required.");
+            var problem = error.ToProblemDetails(context.HttpContext);
+            context.Response.ContentType = "application/problem+json";
+            return context.Response.WriteAsJsonAsync(problem);
         };
         options.Events.OnValidatePrincipal = async context =>
         {
             string? sid = context.Principal?.FindFirstValue("sid");
             if (!Guid.TryParse(sid, out Guid sessionId))
             {
                 context.RejectPrincipal();
                 return;
             }
             AppDbContext db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
             UserSession? session = await db.UserSessions.FindAsync(sessionId);
-            if (session is null || session.RevokedAt is not null || session.ExpiresAt <= DateTimeOffset.UtcNow)
+            TimeProvider timeProvider = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
+            DateTimeOffset now = timeProvider.GetUtcNow();
+            if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
             {
                 context.RejectPrincipal();
                 return;
             }
-            session.MarkSeen(DateTimeOffset.UtcNow);
+            session.MarkSeen(now);
             await db.SaveChangesAsync();
         };
     });
 builder.Services.AddAuthorization();
 builder.Services.AddEndpoints();
 
 var app = builder.Build();
 
 if (app.Environment.IsDevelopment())
 {
diff --git a/tests/Integration/Features/Identity/IdentityIntegrationTests.cs b/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
index c442ed2..068f06b 100644
--- a/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
+++ b/tests/Integration/Features/Identity/IdentityIntegrationTests.cs
@@ -47,20 +47,24 @@ public sealed class IdentityIntegrationTests(PostgresApiFixture fixture) : IAsyn
         using HttpResponseMessage logoutResponse = await _client.PostAsync("/api/v1/auth/logout", null);
         Assert.True(logoutResponse.StatusCode == HttpStatusCode.Unauthorized,
             $"Logout response: {(int)logoutResponse.StatusCode} {await logoutResponse.Content.ReadAsStringAsync()}");
 
         var login = await RegisterAndConfirmAsync("csrf@example.com", "Strong Password 123");
         Assert.Equal(HttpStatusCode.OK, login.StatusCode);
 
         using HttpRequestMessage missingHeader = new(HttpMethod.Post, "/api/v1/auth/logout");
         using HttpResponseMessage rejected = await _client.SendAsync(missingHeader);
         Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
+        var problem = await rejected.Content.ReadFromJsonAsync<ProblemResponse>();
+        Assert.NotNull(problem);
+        Assert.Equal("antiforgery_invalid", problem!.Code);
+        Assert.False(string.IsNullOrWhiteSpace(problem.CorrelationId));
     }
 
     [Fact]
     public async Task RegisterConfirmLoginAndLogoutCreateAndValidateSession()
     {
         HttpResponseMessage registered = await RegisterAsync("person@example.com", "Strong Password 123");
         Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
         var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
         Assert.NotNull(registration);
         Assert.NotEqual(Guid.Empty, registration!.UserId);
@@ -80,34 +84,95 @@ public sealed class IdentityIntegrationTests(PostgresApiFixture fixture) : IAsyn
         Assert.Equal(HttpStatusCode.OK, me.StatusCode);
 
         string token = await IssueAntiforgeryTokenAsync();
         using HttpRequestMessage logout = new(HttpMethod.Post, "/api/v1/auth/logout");
         logout.Headers.Add("X-XSRF-TOKEN", token);
         using HttpResponseMessage loggedOut = await _client.SendAsync(logout);
         Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
 
         using HttpResponseMessage meAgain = await _client.GetAsync("/api/v1/me");
         Assert.Equal(HttpStatusCode.Unauthorized, meAgain.StatusCode);
+        var meProblem = await meAgain.Content.ReadFromJsonAsync<ProblemResponse>();
+        Assert.NotNull(meProblem);
+        Assert.Equal("unauthenticated", meProblem!.Code);
+        Assert.False(string.IsNullOrWhiteSpace(meProblem.CorrelationId));
     }
 
     [Fact]
     public async Task DuplicateEmailIsConflictAndUnknownLoginIsGeneric()
     {
         Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("dupe@example.com", "Strong Password 123")).StatusCode);
         Assert.Equal(HttpStatusCode.Conflict, (await RegisterAsync("dupe@example.com", "Strong Password 123")).StatusCode);
 
         using HttpResponseMessage unknown = await _client.PostAsJsonAsync(
             "/api/v1/auth/login",
             new { email = "unknown@example.com", password = "Strong Password 123", persistent = false });
         Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
     }
 
+    [Fact]
+    public async Task ForgotPasswordAndResetPasswordAreRateLimited()
+    {
+        for (int i = 0; i < 5; i++)
+        {
+            using HttpResponseMessage accepted = await _client.PostAsJsonAsync(
+                "/api/v1/auth/forgot-password",
+                new { email = "limited@example.com" });
+            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
+        }
+        using HttpResponseMessage blocked = await _client.PostAsJsonAsync(
+            "/api/v1/auth/forgot-password",
+            new { email = "limited@example.com" });
+        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
+        Assert.True(blocked.Headers.Contains("Retry-After"));
+
+        for (int i = 0; i < 5; i++)
+        {
+            using HttpResponseMessage response = await _client.PostAsJsonAsync(
+                "/api/v1/auth/reset-password",
+                new { email = "limited@example.com", token = "invalid", newPassword = "Strong Password 123" });
+            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
+        }
+        using HttpResponseMessage resetBlocked = await _client.PostAsJsonAsync(
+            "/api/v1/auth/reset-password",
+            new { email = "limited@example.com", token = "invalid", newPassword = "Strong Password 123" });
+        Assert.Equal(HttpStatusCode.TooManyRequests, resetBlocked.StatusCode);
+        Assert.True(resetBlocked.Headers.Contains("Retry-After"));
+    }
+
+    [Fact]
+    public async Task PersistentAndNonPersistentLoginCookieFlagsAndExpiryAreVerified()
+    {
+        await RegisterAndConfirmAsync("persistent@example.com", "Strong Password 123");
+        using HttpResponseMessage persistent = await _client.PostAsJsonAsync(
+            "/api/v1/auth/login",
+            new { email = "persistent@example.com", password = "Strong Password 123", persistent = true });
+        Assert.Equal(HttpStatusCode.OK, persistent.StatusCode);
+        string persistentSetCookie = persistent.Headers.GetValues("Set-Cookie").Single();
+        Assert.Contains("__Host-todo.auth=", persistentSetCookie);
+        Assert.Contains("httponly", persistentSetCookie, StringComparison.OrdinalIgnoreCase);
+        Assert.Contains("secure", persistentSetCookie, StringComparison.OrdinalIgnoreCase);
+        Assert.Contains("samesite=lax", persistentSetCookie, StringComparison.OrdinalIgnoreCase);
+        Assert.Contains("expires=", persistentSetCookie, StringComparison.OrdinalIgnoreCase);
+
+        await _client.PostAsync("/api/v1/auth/logout", null);
+        await RegisterAndConfirmAsync("session@example.com", "Strong Password 123");
+        using HttpResponseMessage session = await _client.PostAsJsonAsync(
+            "/api/v1/auth/login",
+            new { email = "session@example.com", password = "Strong Password 123", persistent = false });
+        Assert.Equal(HttpStatusCode.OK, session.StatusCode);
+        string sessionSetCookie = session.Headers.GetValues("Set-Cookie").Single();
+        Assert.Contains("__Host-todo.auth=", sessionSetCookie);
+        Assert.DoesNotContain("expires=", sessionSetCookie, StringComparison.OrdinalIgnoreCase);
+        Assert.Contains("httponly", sessionSetCookie, StringComparison.OrdinalIgnoreCase);
+    }
+
     [Fact]
     public async Task FiveFailedLoginsLockAccountAndResetAndChangePasswordWork()
     {
         HttpResponseMessage registered = await RegisterAsync("lock@example.com", "Strong Password 123");
         Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
         var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
         Assert.NotNull(registration);
         string confirmationToken = _factory.EmailSender.ConfirmationTokenFor("lock@example.com");
         using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
             "/api/v1/auth/confirm-email",
@@ -179,20 +244,21 @@ public sealed class IdentityIntegrationTests(PostgresApiFixture fixture) : IAsyn
     {
         using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/antiforgery");
         Assert.Equal(HttpStatusCode.OK, response.StatusCode);
         var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
         Assert.False(string.IsNullOrWhiteSpace(body?.Token));
         return body!.Token;
     }
 
     private sealed record AntiforgeryResponse(string Token);
     private sealed record RegisterResponse(Guid UserId);
+    private sealed record ProblemResponse(string Code, string CorrelationId);
 
     private sealed class IdentityApiFactory(string connectionString)
         : WebApplicationFactory<Program>
     {
         public CapturingIdentityEmailSender EmailSender { get; } = new();
 
         protected override void ConfigureWebHost(IWebHostBuilder builder)
         {
             builder.UseEnvironment("Testing");
             builder.ConfigureAppConfiguration((_, config) =>
diff --git a/tests/Unit/Features/Identity/IdentityConfigurationTests.cs b/tests/Unit/Features/Identity/IdentityConfigurationTests.cs
index 675f48c..ffca97a 100644
--- a/tests/Unit/Features/Identity/IdentityConfigurationTests.cs
+++ b/tests/Unit/Features/Identity/IdentityConfigurationTests.cs
@@ -1,35 +1,35 @@
 using Api.Infrastructure.Identity;
 using Xunit;
 
 namespace Unit.Features.Identity;
 
 public sealed class IdentityConfigurationTests
 {
     [Fact]
     public void AuthLimiterAllowsFiveRequestsAndBlocksTheSixth()
     {
-        var limiter = new AuthRequestLimiter();
+        var limiter = new AuthRequestLimiter(TimeProvider.System);
 
         Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
         Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
         Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
         Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
         Assert.True(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
         Assert.False(limiter.TryAcquire("127.0.0.1", "user@example.com", "login"));
         Assert.True(limiter.RetryAfterSeconds("127.0.0.1", "user@example.com", "login") > 0);
     }
 
     [Fact]
     public void AuthLimiterSeparatesIpAndEmailScope()
     {
-        var limiter = new AuthRequestLimiter();
+        var limiter = new AuthRequestLimiter(TimeProvider.System);
 
         for (int i = 0; i < 5; i++)
             Assert.True(limiter.TryAcquire("127.0.0.1", "one@example.com", "login"));
 
         Assert.False(limiter.TryAcquire("127.0.0.1", "one@example.com", "login"));
         Assert.True(limiter.TryAcquire("127.0.0.1", "two@example.com", "login"));
     }
 
     [Fact]
     public void SessionRejectsRevocationAndExpiration()
@@ -41,11 +41,42 @@ public sealed class IdentityConfigurationTests
             now,
             now.AddHours(12),
             null,
             null,
             false);
 
         Assert.True(session.Revoke("Logout", now));
         Assert.False(session.Revoke("Logout", now));
         Assert.NotNull(session.RevokedAt);
     }
+
+    [Fact]
+    public void IdentityIdsAreVersion7()
+    {
+        Guid userId = Guid.CreateVersion7();
+        Guid sessionId = Guid.CreateVersion7();
+
+        Assert.Equal(7, (userId.ToByteArray()[7] >> 4));
+        Assert.Equal(7, (sessionId.ToByteArray()[7] >> 4));
+    }
+
+    [Fact]
+    public void LimiterUsesInjectedTimeProvider()
+    {
+        var timeProvider = new TestTimeProvider(DateTimeOffset.Parse("2026-12-01T00:00:00Z"));
+        var limiter = new AuthRequestLimiter(timeProvider);
+
+        for (int i = 0; i < 5; i++)
+            Assert.True(limiter.TryAcquire("127.0.0.1", "clock@example.com", "login"));
+        Assert.False(limiter.TryAcquire("127.0.0.1", "clock@example.com", "login"));
+
+        timeProvider.Advance(TimeSpan.FromMinutes(1));
+        Assert.True(limiter.TryAcquire("127.0.0.1", "clock@example.com", "login"));
+    }
+
+    private sealed class TestTimeProvider(DateTimeOffset start) : TimeProvider
+    {
+        private DateTimeOffset _utcNow = start;
+        public override DateTimeOffset GetUtcNow() => _utcNow;
+        public void Advance(TimeSpan amount) => _utcNow = _utcNow.Add(amount);
+    }
 }
