export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  code?: string
  correlationId?: string
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly correlationId?: string
  readonly fieldErrors?: Record<string, string[]>

  constructor(problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? 'The request failed.')
    this.name = 'ApiError'
    this.status = problem.status ?? 500
    this.code = problem.code ?? 'unexpected'
    this.correlationId = problem.correlationId
    this.fieldErrors = problem.errors
  }
}

const messages: Record<string, string> = {
  validation_failed: 'Please check the highlighted fields.',
  unauthenticated: 'Your session has expired. Please sign in again.',
  permission_denied: 'You do not have permission to do that.',
  not_found: 'That item could not be found.',
  concurrency_conflict: 'Someone changed this first. Reload and try again.',
  invalid_credentials: 'The email or password is incorrect.',
  account_locked: 'Your account is temporarily locked. Try again later.',
  email_not_confirmed: 'Confirm your email address before signing in.',
  email_already_registered: 'That email address is already registered.',
  rate_limited: 'Too many attempts. Please wait a moment.',
  if_match_required: 'This item could not be updated because it changed.',
  todo_archived: 'This todo is archived and is read-only.',
  workspace_archived: 'This workspace is archived and is read-only.',
  workspace_limit_reached: 'You have reached the workspace limit.',
  reminder_in_past: 'The reminder time must be in the future.',
  reminder_exists: 'An identical reminder already exists.',
  too_many_reminders: 'This recipient already has the maximum reminders.',
  recurrence_exists: 'A recurrence rule already exists for this todo.',
  invitation_expired: 'This invitation has expired.',
  invitation_unavailable: 'This invitation is no longer available.',
  email_mismatch: 'This invitation is for a different email address.',
  duplicate_name: 'That name is already in use.',
  category_scope_mismatch: 'The category does not belong to this scope.',
  tag_scope_mismatch: 'The tag does not belong to this scope.',
  too_many_tags: 'This todo already has the maximum number of tags.',
  export_too_large: 'The export is too large. Narrow the filters.',
  owner_must_transfer: 'Transfer ownership before leaving the workspace.',
  final_owner: 'The owner cannot be changed or removed.',
  admin_guard: 'That action is not allowed on this account.',
  mfa_required_for_role: 'Multi-factor authentication is required for this action.',
  mandatory_notification: 'This notification type cannot be disabled.',
  last_login_method: 'This is your last usable sign-in method.',
  unknown_category: 'That notification category is not recognised.',
  invalid_time_zone: 'That time zone is not recognised.',
  invalid_locale: 'That locale is not recognised.',
  confirmation_mismatch: 'The confirmation text does not match.',
  restore_not_deleted: 'This todo is not deleted.',
  retention_expired: 'This todo can no longer be restored.',
  invalid_current_password: 'The current password is incorrect.',
  invalid_password: 'The password is incorrect.',
  mfa_not_enabled: 'Multi-factor authentication is not enabled.',
  mfa_already_enabled: 'Multi-factor authentication is already enabled.',
  invalid_code: 'That code is not valid.',
  token_invalid: 'That link is invalid or has expired.',
  token_expired: 'That link has expired.',
  provider_unknown: 'That sign-in provider is not available.',
  provider_unavailable: 'That sign-in provider is temporarily unavailable.',
  external_already_linked: 'That provider is already linked.',
  not_pending_deletion: 'This account is not pending deletion.',
  owns_workspaces: 'Transfer or delete your workspaces first.',
}

export function messageFor(error: unknown): string {
  if (error instanceof ApiError) {
    return messages[error.code] ?? error.message
  }
  if (error instanceof Error) {
    return error.message
  }
  return 'Something went wrong.'
}
