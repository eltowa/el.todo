import { reactive } from 'vue'
import { translate, type MessageKey } from './messages'

interface I18nConfig {
  locale: string
  timeZone: string
}

const config = reactive<I18nConfig>({ locale: 'en', timeZone: 'UTC' })

/** Called by the app shell when the signed-in user's profile loads. */
export function configureI18n(
  locale: string | null | undefined,
  timeZone: string | null | undefined,
): void {
  config.locale = locale && locale.length > 0 ? locale : 'en'
  config.timeZone = timeZone && timeZone.length > 0 ? timeZone : 'UTC'
}

export function currentLocale(): string {
  return config.locale
}

export function currentTimeZone(): string {
  return config.timeZone
}

export function t(key: MessageKey, params?: Record<string, string | number>): string {
  return translate(key, params, config.locale)
}

function toDate(value: string | number | Date): Date {
  return value instanceof Date ? value : new Date(value)
}

/** Date in the user's locale and time zone (e.g. "2 Dec 2026"). */
export function formatDate(
  value: string | number | Date,
  options?: Intl.DateTimeFormatOptions,
): string {
  return new Intl.DateTimeFormat(config.locale, {
    timeZone: config.timeZone,
    dateStyle: 'medium',
    ...options,
  }).format(toDate(value))
}

/** Date and time in the user's locale and time zone (e.g. "2 Dec 2026, 14:30"). */
export function formatDateTime(
  value: string | number | Date,
  options?: Intl.DateTimeFormatOptions,
): string {
  return new Intl.DateTimeFormat(config.locale, {
    timeZone: config.timeZone,
    dateStyle: 'medium',
    timeStyle: 'short',
    ...options,
  }).format(toDate(value))
}

export function formatNumber(value: number, options?: Intl.NumberFormatOptions): string {
  return new Intl.NumberFormat(config.locale, options).format(value)
}

export type { MessageKey }
