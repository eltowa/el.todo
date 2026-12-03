### Task 4: Implement Identity vertical slices

**Files:**
- Create: `src/Api/Features/Identity/RegisterUser/RegisterUser.cs`
- Create: `src/Api/Features/Identity/ConfirmEmail/ConfirmEmail.cs`
- Create: `src/Api/Features/Identity/Login/Login.cs`
- Create: `src/Api/Features/Identity/Logout/Logout.cs`
- Create: `src/Api/Features/Identity/RequestPasswordReset/RequestPasswordReset.cs`
- Create: `src/Api/Features/Identity/ResetPassword/ResetPassword.cs`
- Create: `src/Api/Features/Identity/ChangePassword/ChangePassword.cs`
- Create: `src/Api/Features/Identity/GetAntiforgeryToken/GetAntiforgeryToken.cs`
- Create: `src/Api/Services/Identity/IIdentityEmailSender.cs`
- Create: `src/Api/Infrastructure/Identity/LoggingIdentityEmailSender.cs`
- Create: `src/Api/Features/Identity/GetCurrentUser/GetCurrentUser.cs`
- Modify: `global.json`
- Test: `tests/Unit/Features/Identity/*Tests.cs`
- Test: `tests/Integration/Features/Identity/*Tests.cs`

**Interfaces:**
- Produces: `POST /api/v1/auth/register`, `/api/v1/auth/confirm-email`, `/api/v1/auth/login`, `/api/v1/auth/logout`, `/api/v1/auth/forgot-password`, `/api/v1/auth/reset-password`, `PUT /api/v1/me/password`, `GET /api/v1/me`, and `GET /api/v1/auth/antiforgery`, matching the TTD v2 API catalogue.
- Produces: cookie `__Host-todo.auth` and session row validation.
- Produces: `IIdentityEmailSender.SendConfirmationAsync` and `SendPasswordResetAsync`; integration tests replace it with a capturing test implementation.

- [ ] **Step 1: Configure the xUnit v3 test runner and write failing Identity tests.**

Add `"test": { "runner": "Microsoft.Testing.Platform" }` to `global.json`, then write registration, login, password, current-user and antiforgery integration tests. This is test-runner configuration required for .NET 11 `dotnet test`, not a production behavior change. Run the new tests and confirm they fail for the missing Identity slices.

Assert success, duplicate email, invalid credentials, lockout after five failures, email confirmation, reset, password change, current-user and antiforgery behavior; a capturing test email sender supplies confirmation/reset tokens without exposing them through production endpoints.

- [ ] **Step 2: Implement Identity configuration.**

Configure minimum password length 12 with no composition rules, five-attempt lockout for 15 minutes, and auth rate limit 5 requests/minute per IP+email. Use the `__Host-todo.auth` HttpOnly, Secure, SameSite=Lax cookie; persistent sessions slide for 14 days and non-persistent sessions expire after 12 hours. Configure antiforgery with the `X-XSRF-TOKEN` header; `GET /api/v1/auth/antiforgery` returns `{ "token": "..." }`. Authenticated state-changing requests without the token return 400; anonymous authentication endpoints remain anonymous. Configure secure token providers. Register Identity stores and cookie authentication in `Program.cs`. Login and password-reset responses must not disclose whether an email exists; rate-limit responses include `Retry-After`.

- [ ] **Step 3: Implement one slice file per use case.**

Each static class nests `Request`, `Response`, `Validator`, `Endpoint` and `Handler`; anonymous auth endpoints use explicit `AllowAnonymous`. Implement `GET /api/v1/me` for the authenticated current-user response, `GET /api/v1/auth/antiforgery` to issue the CSRF token, and `PUT /api/v1/me/password` for password changes.

The logging email sender must never log email addresses, tokens, passwords or message bodies.

- [ ] **Step 4: Write session validation and logout behavior.**

Create `user_sessions` for login, revoke on logout, and reject revoked sid claims.

- [ ] **Step 5: Verify Identity tests.**

Run `dotnet test tests/Unit/Unit.csproj --filter Identity && dotnet test tests/Integration/Integration.csproj --filter Identity`.
Expected: unit and HTTP integration tests pass.

