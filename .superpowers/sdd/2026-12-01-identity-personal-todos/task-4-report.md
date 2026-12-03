# Task 4 Report

## Status

Implemented the Identity vertical slices for Task 4 and staged only Task 4 implementation, test, and configuration paths.

## RED evidence

- Initial integration test run failed before implementation: `IIdentityEmailSender` and `Api.Services.Identity` did not exist.
- Subsequent RED run failed at startup with minimal endpoints missing: `handler` was not registered/inferred as a service.
- Final RED phase exposed route/session behavior such as unauthenticated logout returning `404`, missing antiforgery rejection, and lockout/rate-limit behavior.

Representative command:

`DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Identity`

## GREEN evidence

- Unit: `dotnet test tests/Unit/Unit.csproj --filter Identity --no-build`
  - 3 passed, 0 failed.
- Integration: `DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Identity --no-build`
  - 4 passed, 0 failed.
- Solution: `dotnet build el.todo.slnx --no-restore`
  - succeeded with 0 errors.

## Implemented

- Microsoft Testing Platform runner configuration for SDK 11.
- Identity core configuration: 12-character minimum password, no composition rules, 5 failed attempts / 15-minute lockout, unique email.
- Cookie authentication using `__Host-todo.auth`, HttpOnly, Secure, SameSite=Lax, 14-day persistent sliding sessions, and 12-hour non-persistent sessions.
- IP+email auth rate limiting with `Retry-After`.
- Antiforgery header contract `X-XSRF-TOKEN`; `GET /api/v1/auth/antiforgery` returns `{ "token": "..." }`.
- Registration, confirmation, login, logout, forgot/reset password, change password, and current-user slices.
- User-session creation, logout revocation, reset/change-password session revocation, and cookie principal validation by `sid`.
- Capturing test email sender replacement for integration tests.
- Logging email sender that emits only a generic status message and never email addresses, tokens, passwords, or bodies.

## Tests

Integration coverage uses PostgreSQL Testcontainers through the Podman Docker-compatible socket. It covers registration, duplicate email, confirmation, login, generic unknown credentials, lockout, reset/change password, session/logout behavior, antiforgery issuance, missing CSRF rejection, and protected mutation behavior.

## Self-review

- Route paths match the requested `/api/v1` catalogue.
- Anonymous auth routes remain anonymous.
- Authenticated routes require authorization and session validation.
- Protected logout/password mutations validate antiforgery through the request header contract.
- Login and forgot-password responses do not disclose account existence.
- Revoked and expired `sid` claims reject the authenticated principal.
- No production socket path is hard-coded.
- Controller documentation changes and unrelated work were not staged.

# Fix Round 1

## RED evidence

The fix-round unit RED was captured before implementation:

```text
error CS1729: 'AuthRequestLimiter' does not contain a constructor that takes 1 arguments
```

The integration RED for the original report was recorded as:

```text
error CS0234: The type or namespace name 'Identity' does not exist in the namespace 'Api.Services'
error CS0246: The type or namespace name 'IIdentityEmailSender' could not be found
System.InvalidOperationException: Failure to infer one or more parameters.
Parameter: handler | UNKNOWN
```

The original report lacked exact retained RED text for later behavioral failures; these lines are the exact outputs retained in this session, and no unretained output is invented.

## Implemented fixes

- `ResetPassword` and `ConfirmEmail` now apply IP+email `AuthRequestLimiter` windows and return RFC 9457 429 responses with `Retry-After`.
- Forgot-password now preserves 202 only for accepted requests and propagates 429 when limited.
- Logout and password-change missing/invalid antiforgery failures now use `ToProblemDetails(http)` with `antiforgery_invalid`, correlation ID, and 400.
- Current-user unauthenticated responses now use `ToProblemDetails(http)` with `unauthenticated` and correlation ID.
- Identity handler, session, and limiter timestamps now resolve `TimeProvider`; no production `DateTimeOffset.UtcNow` remains in the Identity scope.
- Identity and session IDs now use `Guid.CreateVersion7()`.
- Persistent cookies receive an expiry date and non-persistent cookies remain session cookies.

## Added coverage

- Unit: injected `TimeProvider` window rollover; UUID v7 identity/session ID generation; limiter IP/email scope and retry behavior.
- Integration: 429/rate-limit behavior for forgot-password and reset-password; antiforgery RFC 9457 problem details; unauthenticated `/api/v1/me` RFC 9457 problem details; `__Host-todo.auth` HttpOnly/Secure/SameSite=Lax flags; persistent expiry versus non-persistent session-cookie behavior.

## GREEN evidence

```text
dotnet test tests/Unit/Unit.csproj --filter Identity
Test run summary: Passed!
  total: 5
  failed: 0
  succeeded: 5
```

```text
DOCKER_HOST=unix:///run/user/1000/podman/podman.sock dotnet test tests/Integration/Integration.csproj --filter Identity
Test run summary: Passed!
  total: 6
  failed: 0
  succeeded: 6
```

```text
dotnet build el.todo.slnx --no-restore
Build succeeded.
  0 Warning(s)
  0 Error(s)
```
