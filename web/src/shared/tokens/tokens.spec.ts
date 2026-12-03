import { describe, expect, it } from 'vitest'
import { applyTokens, semanticToVariables } from './index'
import { darkTokens, lightTokens } from './semantic'

describe('design tokens', () => {
  it('maps semantic tokens to css variables', () => {
    const vars = semanticToVariables(lightTokens)
    expect(vars['--color-primary']).toBe(lightTokens.primary)
    expect(vars['--color-surface']).toBe(lightTokens.surface)
    expect(vars['--color-text']).toBe(lightTokens.text)
  })

  it('applies a theme to an element', () => {
    const el = document.createElement('div')
    applyTokens('dark', el)
    expect(el.getAttribute('data-theme')).toBe('dark')
    expect(el.style.getPropertyValue('--color-surface')).toBe(darkTokens.surface)
    expect(el.style.getPropertyValue('--space-5')).toBe('16px')
  })
})
