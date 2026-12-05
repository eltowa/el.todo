# OWASP Top 10 (2021) control map

This checklist maps the OWASP Top 10 core requirements to the controls in this
repository. It is intentionally evidence-based: every row points at the code or
the gate that proves the control exists.

| OWASP category | Controls | Evidence |
|---|---|---|
| **A01 Broken access control** | JWT-authenticated requests are authorized per slice, with workspace/todo visibility and the effective role + custom-role + grant union enforced in the shared security services. Anonymous endpoints are explicitly marked. | `src/Api/Infrastructure/Security/{TodoAccess,WorkspaceAccess,GlobalRoleGuard}.cs`; `tests/Integration/Security/{AuthorizationSweepTests,R2GateTests,TodoAccessVisibilityTests}.cs` |
| **A02 Cryptographic failures** | HTTPS redirect and HSTS outside Development; JWT access tokens signed with a configured key; refresh tokens are 512-bit random values stored only as SHA-256 hashes; Identity hashes passwords and tokens; no secrets in the committed configuration. TLS terminates at nginx in containers. | `src/Api/Configurations/{SecurityConfigurationExtensions,IdentityConfigurationExtensions,PipelineExtensions}.cs`; `deploy/nginx.conf` |
| **A03 Injection** | EF Core parameterized queries only; raw SQL uses positional parameters (no string concatenation of user input); FluentValidation validates every command/query DTO before the handler runs. | Entity configurations under `src/Api/Infrastructure/Persistence/Configurations`; `src/Api/Common/Validation/ValidationFilter.cs`; validators beside each slice |
| **A04 Insecure design** | Sessions are server-side records validated against the security stamp on every JWT and refresh call; refresh tokens rotate on use and the previous value is rejected; account lockout and per-IP/per-email rate limits are part of the design, not add-ons. | `src/Api/Configurations/IdentityConfigurationExtensions.cs`; `src/Api/Features/Identity/Refresh/RefreshToken.cs`; `src/Api/Common/Http/RateLimitPolicies.cs`; `tests/Integration/Security/BearerAuthenticationTests.cs` |
| **A05 Security misconfiguration** | Dedicated security-header middleware, API CSP and `no-store`, `Server` header suppressed, 10 MB request-body cap, 30 s header timeout, generic 500 responses, Scalar/OpenAPI only in Development, nginx `server_tokens off`. | `src/Api/Common/Http/{SecurityHeadersMiddleware,GlobalExceptionHandler}.cs`; `src/Api/Configurations/{SecurityConfigurationExtensions,PipelineExtensions}.cs`; `deploy/nginx.conf`; `tests/Integration/Security/SecurityHeadersTests.cs`; `tests/Unit/Security/GlobalExceptionHandlerTests.cs` |
| **A06 Vulnerable and outdated components** | `just audit dependencies` runs `dotnet list package --vulnerable --include-transitive` and `npm audit --audit-level=high`; CI runs the same recipe in a non-blocking dependency job. The production npm tree reports 0 vulnerabilities; five moderate advisories remain in the dev-only `@vue/test-utils → js-beautify → editorconfig/minimatch` chain (no fixed upstream release), and the task fails only at high/critical severity. | `tasks/audit.just`; `.github/workflows/ci.yml` (`security` job)` |
| **A07 Identification and authentication failures** | ASP.NET Core Identity with 12-character passwords, unique email, 5-attempt/15-minute lockout, rate limits on login/register/reset/resend, short-lived JWT access tokens with rotating refresh tokens, session revocation via security stamp. | `src/Api/Configurations/IdentityConfigurationExtensions.cs`; `src/Api/Common/Http/RateLimitPolicies.cs`; `src/Api/Features/Identity/*` |
| **A08 Software and data integrity failures** | State changes require a valid bearer token; JSON enums are string-only (`allowIntegerValues: false`); no polymorphic/arbitrary-type deserialization; security events are written to the audit table. | `src/Api/Configurations/{ApiConfigurationExtensions,SecurityConfigurationExtensions}.cs`; `src/Api/Infrastructure/Audit`; `src/Api/Domain/Identity/SecurityAuditEvent.cs` |
| **A09 Security logging and monitoring failures** | Every request gets a validated correlation id echoed in the response and problem details; unhandled exceptions are logged with that id but not returned to the client; security-relevant identity events are audited; log-leak tests assert secrets/tokens never reach logs. | `src/Api/Common/Http/{CorrelationIdMiddleware,GlobalExceptionHandler}.cs`; `tests/Integration/Security/LogLeakTests.cs`; `src/Api/Infrastructure/Audit` |
| **A10 Server-side request forgery** | Browser requests only talk to the same-origin API; there is no CORS middleware; outbound HTTP clients are created per configured external-auth provider rather than from user-supplied URLs. | `src/Api/Configurations/{ApiConfigurationExtensions,IdentityConfigurationExtensions}.cs`; `tests/Integration/Security/SecurityHeadersTests.cs` (`CrossOriginRequestsDoNotReceiveCorsPermission`) |

## Repeatable checks

```bash
just audit dependencies   # A06: known-vulnerable .NET and npm packages
just test integration     # A01/A07/A09: authorization sweep, bearer auth, log leakage
just test unit            # A05: exception shielding, status mapping
just lint all             # formatting/style gate
```

## Reporting a vulnerability

Do not open a public issue for a suspected vulnerability. Contact the maintainer
directly with the affected endpoint, reproduction steps and the correlation id
from the response, then allow time for a fix before disclosure.
