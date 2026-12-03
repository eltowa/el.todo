import { palette } from './primitives'

/** Semantic tokens: meaning, referencing primitives. Components consume only these. */
export interface SemanticTokens {
  surface: string
  surfaceRaised: string
  surfaceSunken: string
  surfaceHover: string
  border: string
  borderStrong: string
  text: string
  textMuted: string
  textSubtle: string
  textInverse: string
  primary: string
  primaryHover: string
  primaryActive: string
  primarySoft: string
  onPrimary: string
  focusRing: string
  success: string
  successSoft: string
  warning: string
  warningSoft: string
  danger: string
  dangerSoft: string
  info: string
  infoSoft: string
  overlay: string
}

export const lightTokens: SemanticTokens = {
  surface: palette.neutral[50],
  surfaceRaised: palette.neutral[0],
  surfaceSunken: palette.neutral[100],
  surfaceHover: palette.neutral[100],
  border: palette.neutral[200],
  borderStrong: palette.neutral[300],
  text: palette.neutral[900],
  textMuted: palette.neutral[600],
  textSubtle: palette.neutral[500],
  textInverse: palette.neutral[0],
  primary: palette.brand[600],
  primaryHover: palette.brand[700],
  primaryActive: palette.brand[800],
  primarySoft: palette.brand[50],
  onPrimary: palette.neutral[0],
  focusRing: palette.brand[500],
  success: palette.success[600],
  successSoft: palette.success[50],
  warning: palette.warning[600],
  warningSoft: palette.warning[50],
  danger: palette.danger[600],
  dangerSoft: palette.danger[50],
  info: palette.info[600],
  infoSoft: palette.info[50],
  overlay: 'rgba(15, 23, 42, 0.45)',
}

export const darkTokens: SemanticTokens = {
  surface: palette.neutral[1000],
  surfaceRaised: palette.neutral[900],
  surfaceSunken: '#020617',
  surfaceHover: palette.neutral[800],
  border: palette.neutral[700],
  borderStrong: palette.neutral[600],
  text: palette.neutral[50],
  textMuted: palette.neutral[300],
  textSubtle: palette.neutral[400],
  textInverse: palette.neutral[900],
  primary: palette.brand[400],
  primaryHover: palette.brand[300],
  primaryActive: palette.brand[200],
  primarySoft: 'rgba(99, 102, 241, 0.16)',
  onPrimary: palette.neutral[1000],
  focusRing: palette.brand[400],
  success: palette.success[400],
  successSoft: 'rgba(16, 185, 129, 0.16)',
  warning: palette.warning[400],
  warningSoft: 'rgba(245, 158, 11, 0.16)',
  danger: palette.danger[400],
  dangerSoft: 'rgba(239, 68, 68, 0.16)',
  info: palette.info[400],
  infoSoft: 'rgba(14, 165, 233, 0.16)',
  overlay: 'rgba(2, 6, 23, 0.6)',
}
