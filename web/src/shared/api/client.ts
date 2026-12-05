import { ApiError, type ProblemDetails } from './problem'
import { clearAuthTokens, getAccessToken, getRefreshToken, storeAuthTokens } from '@/shared/auth/token'

const BASE_URL = '/api/v1'

export type HttpMethod = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'

export interface RequestOptions {
  method?: HttpMethod
  body?: unknown
  query?: Record<string, unknown>
  headers?: Record<string, string>
  signal?: AbortSignal
}

function buildUrl(path: string, query?: Record<string, unknown>): string {
  const url = `${BASE_URL}${path}`
  if (!query) return url
  const params = new URLSearchParams()
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null || value === '') continue
    if (Array.isArray(value)) {
      for (const item of value) params.append(key, String(item))
    } else {
      params.append(key, String(value))
    }
  }
  const qs = params.toString()
  return qs ? `${url}?${qs}` : url
}

let refreshRequest: Promise<string | null> | null = null

async function refreshAccessToken(): Promise<string | null> {
  const refreshToken = getRefreshToken()
  if (!refreshToken) return null

  const response = await fetch(`${BASE_URL}/auth/refresh`, {
    method: 'POST',
    headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
    body: JSON.stringify({ refreshToken }),
  })
  if (!response.ok) {
    clearAuthTokens()
    return null
  }

  const tokens = (await response.json()) as {
    accessToken: string
    refreshToken: string
    expiresAt: string
    persistent: boolean
  }
  storeAuthTokens(tokens)
  return tokens.accessToken
}

function refreshOnce(): Promise<string | null> {
  refreshRequest ??= refreshAccessToken().finally(() => {
    refreshRequest = null
  })
  return refreshRequest
}

async function parse<T>(response: Response): Promise<T> {
  if (response.status === 204) return undefined as T
  const text = await response.text()
  const json = text ? (JSON.parse(text) as unknown) : undefined
  if (!response.ok) {
    const problem = (json ?? {}) as ProblemDetails
    throw new ApiError({ ...problem, status: response.status })
  }
  return json as T
}

function authHeaders(): Record<string, string> {
  const token = getAccessToken()
  return token ? { Authorization: `Bearer ${token}` } : {}
}

function isAuthPath(path: string): boolean {
  return path === '/auth/login' || path === '/auth/refresh'
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? 'GET'
  const headers: Record<string, string> = {
    Accept: 'application/json',
    ...authHeaders(),
    ...options.headers,
  }
  if (options.body !== undefined) headers['Content-Type'] = 'application/json'

  const send = () =>
    fetch(buildUrl(path, options.query), {
      method,
      headers: {
        ...headers,
        ...authHeaders(),
      },
      credentials: 'omit',
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
      signal: options.signal,
    })

  let response = await send()

  if (response.status === 401 && !isAuthPath(path)) {
    const token = await refreshOnce()
    if (token) {
      headers.Authorization = `Bearer ${token}`
      response = await send()
    }
  }

  return parse<T>(response)
}

export async function apiBlob(path: string, query?: Record<string, unknown>): Promise<Blob> {
  const response = await fetch(buildUrl(path, query), {
    credentials: 'omit',
    headers: { Accept: 'text/csv', ...authHeaders() },
  })
  if (!response.ok) {
    const text = await response.text()
    const json = text ? (JSON.parse(text) as ProblemDetails) : undefined
    throw new ApiError({ ...(json ?? {}), status: response.status })
  }
  return response.blob()
}
