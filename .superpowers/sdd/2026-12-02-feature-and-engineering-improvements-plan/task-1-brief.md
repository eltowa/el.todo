### Task 1 — Pending-2FA cookie helper (unit-testable)
- Add `Features/Identity/_Shared/MfaPendingTicket.cs`: protect/unprotect
  `{ userId, rememberBrowser, expiresAt }` with `IDataProtector` purpose
  `"mfa-pending"`; validate expiry on read.
- Tests `tests/Unit/Features/Identity/MfaPendingTicketTests.cs` (round-trip,
  expiry, tamper).

