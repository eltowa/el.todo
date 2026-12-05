const ACCESS_TOKEN_KEY = 'el.todo.accessToken'
const REFRESH_TOKEN_KEY = 'el.todo.refreshToken'

export interface AuthTokens {
  accessToken: string
  refreshToken: string
  expiresAt?: string
  persistent?: boolean
}

function storage(): Storage | null {
  if (typeof window === 'undefined') return null
  return window.localStorage
}

export function getAccessToken(): string | null {
  return storage()?.getItem(ACCESS_TOKEN_KEY) ?? null
}

export function getRefreshToken(): string | null {
  return storage()?.getItem(REFRESH_TOKEN_KEY) ?? null
}

export function storeAuthTokens(tokens: AuthTokens): void {
  const target = storage()
  if (!target) return
  target.setItem(ACCESS_TOKEN_KEY, tokens.accessToken)
  target.setItem(REFRESH_TOKEN_KEY, tokens.refreshToken)
}

export function clearAuthTokens(): void {
  const target = storage()
  if (!target) return
  target.removeItem(ACCESS_TOKEN_KEY)
  target.removeItem(REFRESH_TOKEN_KEY)
}
