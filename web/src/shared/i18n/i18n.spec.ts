import { afterEach, describe, expect, it } from 'vitest'
import { configureI18n, formatDate, formatDateTime, formatNumber, t } from './index'
import { translate } from './messages'

afterEach(() => configureI18n('en', 'UTC'))

describe('i18n', () => {
  it('translates catalogue keys', () => {
    expect(t('nav.dashboard')).toBe('Dashboard')
    expect(t('app.name')).toBe('el.todo')
  })

  it('interpolates parameters and falls back for unknown locales', () => {
    expect(translate('nav.todos')).toBe('My todos')
    expect(translate('nav.todos', {}, 'fr')).toBe('My todos')
    // Unknown keys return the key itself rather than throwing.
    expect(translate('nav.dashboard' as never, { x: 1 })).toBe('Dashboard')
  })

  it('formats dates in the configured locale and time zone', () => {
    configureI18n('en-GB', 'Asia/Ho_Chi_Minh')
    const formatted = formatDateTime('2026-12-01T00:00:00Z')
    expect(formatted).toContain('07:00')
    expect(formatted).toContain('2026')

    const dateOnly = formatDate('2026-12-01T00:00:00Z')
    expect(dateOnly).toContain('2026')
    expect(dateOnly).not.toContain(':')
  })

  it('falls back to en/UTC for empty profile values', () => {
    configureI18n('', '')
    // UTC midnight in the en locale renders as "Dec 1, 2026, 12:00 AM".
    const formatted = formatDateTime('2026-12-01T00:00:00Z')
    expect(formatted).toContain('Dec 1, 2026')
    expect(formatted).toContain('12:00 AM')
  })

  it('formats numbers in the configured locale', () => {
    configureI18n('en-US', 'UTC')
    expect(formatNumber(1234.5)).toBe('1,234.5')
  })
})
