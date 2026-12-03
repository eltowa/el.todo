import { definePreset } from '@primeuix/themes'
import Aura from '@primeuix/themes/aura'
import { palette } from './primitives'

/**
 * PrimeVue preset derived from the design tokens so third-party components match
 * first-party ones. Dark mode is driven by `[data-theme="dark"]`.
 */
export const TodoPreset = definePreset(Aura, {
  semantic: {
    primary: {
      50: palette.brand[50],
      100: palette.brand[100],
      200: palette.brand[200],
      300: palette.brand[300],
      400: palette.brand[400],
      500: palette.brand[500],
      600: palette.brand[600],
      700: palette.brand[700],
      800: palette.brand[800],
      900: palette.brand[900],
    },
    focusRing: {
      width: '2px',
      style: 'solid',
      color: '{primary.color}',
      offset: '2px',
    },
    colorScheme: {
      light: {
        primary: {
          color: palette.brand[600],
          contrastColor: '#ffffff',
          hoverColor: palette.brand[700],
          activeColor: palette.brand[800],
        },
      },
      dark: {
        primary: {
          color: palette.brand[400],
          contrastColor: palette.neutral[1000],
          hoverColor: palette.brand[300],
          activeColor: palette.brand[200],
        },
      },
    },
  },
})
