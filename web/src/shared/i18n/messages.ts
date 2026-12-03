/**
 * Message catalogue. English is the source language; additional locales can be added
 * as sibling records with the same keys.
 */
export const en = {
  'app.name': 'el.todo',

  'nav.dashboard': 'Dashboard',
  'nav.todos': 'My todos',
  'nav.assigned': 'Assigned to me',
  'nav.workspaces': 'Workspaces',
  'nav.invitations': 'Invitations',
  'nav.organization': 'Categories & tags',
  'nav.savedViews': 'Saved views',
  'nav.notifications': 'Notifications',
  'nav.profile': 'Profile & security',
  'nav.admin': 'Administration',

  'action.profile': 'Profile & security',
  'action.signOut': 'Sign out',
  'action.accountMenu': 'Account menu',
  'action.notifications': 'Notifications',

  'theme.toDark': 'Switch to dark theme',
  'theme.toLight': 'Switch to light theme',

  'common.loading': 'Loading…',
  'common.emptyTitle': 'Nothing here yet',
  'common.retry': 'Try again',

  'a11y.skipToContent': 'Skip to content',
  'a11y.primaryNav': 'Primary',
} as const

export type MessageKey = keyof typeof en

export const catalogues: Record<string, Record<MessageKey, string>> = {
  en,
}

export function translate(
  key: MessageKey,
  params?: Record<string, string | number>,
  locale = 'en',
): string {
  const catalogue = catalogues[locale] ?? catalogues.en
  let message = catalogue[key] ?? catalogues.en[key] ?? key
  if (params) {
    for (const [name, value] of Object.entries(params)) {
      message = message.replaceAll(`{${name}}`, String(value))
    }
  }
  return message
}
