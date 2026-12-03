import { elevation, motion, palette, radius, spacing, typography, zIndex } from './primitives'
import { darkTokens, lightTokens, type SemanticTokens } from './semantic'

export { palette } from './primitives'
export { darkTokens, lightTokens } from './semantic'
export type { SemanticTokens } from './semantic'

export type ThemeName = 'light' | 'dark'

const semanticToCssVar: Record<keyof SemanticTokens, string> = {
  surface: '--color-surface',
  surfaceRaised: '--color-surface-raised',
  surfaceSunken: '--color-surface-sunken',
  surfaceHover: '--color-surface-hover',
  border: '--color-border',
  borderStrong: '--color-border-strong',
  text: '--color-text',
  textMuted: '--color-text-muted',
  textSubtle: '--color-text-subtle',
  textInverse: '--color-text-inverse',
  primary: '--color-primary',
  primaryHover: '--color-primary-hover',
  primaryActive: '--color-primary-active',
  primarySoft: '--color-primary-soft',
  onPrimary: '--color-on-primary',
  focusRing: '--color-focus-ring',
  success: '--color-success',
  successSoft: '--color-success-soft',
  warning: '--color-warning',
  warningSoft: '--color-warning-soft',
  danger: '--color-danger',
  dangerSoft: '--color-danger-soft',
  info: '--color-info',
  infoSoft: '--color-info-soft',
  overlay: '--color-overlay',
}

export function semanticToVariables(tokens: SemanticTokens): Record<string, string> {
  const out: Record<string, string> = {}
  for (const [key, cssVar] of Object.entries(semanticToCssVar)) {
    out[cssVar] = tokens[key as keyof SemanticTokens]
  }
  return out
}

/** All static (theme-independent) variables, emitted once. */
export function staticVariables(): Record<string, string> {
  return {
    ...prefixKeys(spacing),
    ...prefixKeys(radius),
    ...prefixKeys(typography),
    ...prefixKeys(elevation),
    ...prefixKeys(motion),
    ...prefixKeys(zIndex),
  }
}

function prefixKeys(source: Record<string, string>): Record<string, string> {
  const out: Record<string, string> = {}
  for (const [key, value] of Object.entries(source)) {
    out[`--${key}`] = value
  }
  return out
}

export function applyTokens(
  theme: ThemeName,
  target: HTMLElement = document.documentElement,
): void {
  const tokens = theme === 'dark' ? darkTokens : lightTokens
  const variables = { ...staticVariables(), ...semanticToVariables(tokens) }
  for (const [key, value] of Object.entries(variables)) {
    target.style.setProperty(key, value)
  }
  target.setAttribute('data-theme', theme)
}

export const brandRamp = palette.brand
export const surfaceRamp = palette.neutral
