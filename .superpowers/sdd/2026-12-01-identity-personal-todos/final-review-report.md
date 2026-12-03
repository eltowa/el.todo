# Final whole-branch review

## Standards

- Hard documented-standard violations: none.
- `.editorconfig`'s `var` preferences are `silent`; the diff uses `var` repeatedly. This is a judgement-style preference, not a hard violation.
- Possible duplicated-code smell: antiforgery validation/error mapping is repeated across mutation endpoints. This is non-blocking; defer a broad refactor unless a narrowly shared helper is already appropriate.

## Spec

- Medium — OpenAPI snapshot and reproducible type generation are absent. The design requires: “OpenAPI is snapshot checked and type generation remains reproducible.”
- Medium — Validator unit tests for required values and field limits are absent. The design requires: “Validator unit tests cover field limits and required values.”
- Medium — login principal validation checks sid/session expiry/revocation but does not check the session's security stamp against the current user. The design requires: “Store a session row per login and validate the sid/security stamp.”
- Low — README lists “Node.js and npm” without the required Node.js major version.
- Low — possible scope creep: nullable workspace/category and archive metadata plus profile/account-state fields.
- High reviewer claim that reopening a Pending todo is invalid is not confirmed: the operation is an idempotent no-op, the design exempts idempotent reopen from `If-Match`, and the plan/domain tests specify that only Completed changes state.

## Controller rulings

- Implement security-stamp validation, OpenAPI snapshot/type-generation checks, validator unit tests, and explicit Node.js 20+ prerequisites.
- Keep the nullable workspace/category/archive and profile/account-state model fields from the user-supplied TTD. This slice adds no workspace/category/archive management flows; removing fields specified by those plans would risk schema incompatibility.
- Keep Pending reopen as a successful no-op. No state transition occurs; repeated reopen is idempotent.
- Defer the duplicated-antiforgery-helper smell; it is a judgement call and the broad refactor is not required for this slice.
