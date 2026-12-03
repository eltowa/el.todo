import { describe, expect, it } from 'vitest'
import { TodoPreset } from './prime-preset'

describe('TodoPreset', () => {
  it('derives the primary scale and focus ring from the design tokens', () => {
    const preset = TodoPreset as unknown as {
      semantic: {
        primary: Record<number, string>
        focusRing: { color: string }
        colorScheme: { light: { primary: { color: string } }; dark: { primary: { color: string } } }
      }
    }

    expect(preset.semantic.primary[600]).toBeTruthy()
    expect(preset.semantic.primary[500]).toBeTruthy()
    expect(preset.semantic.focusRing.color).toBe('{primary.color}')
    expect(preset.semantic.colorScheme.light.primary.color).toBeTruthy()
    expect(preset.semantic.colorScheme.dark.primary.color).toBeTruthy()
  })
})
