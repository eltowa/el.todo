import { ApiError, type ProblemDetails } from './problem'

const BASE_URL = '/api/v1'

let csrfToken: string | null = null
let csrfRequest: Promise<string> | null = null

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

async function fetchCsrfToken(): Promise<string> {
  const response = await fetch(`${BASE_URL}/auth/antiforgery`, {
    credentials: 'include',
    headers: { Accept: 'application/json' },
  })
  if (!response.ok) {
    throw new ApiError({
      status: response.status,
      code: 'antiforgery_unavailable',
      detail: 'Could not start a secure session.',
    })
  }
  const body = (await response.json()) as { token: string }
  return body.token
}

export async function ensureCsrfToken(): Promise<string> {
  if (csrfToken) return csrfToken
  csrfRequest ??= fetchCsrfToken().then((token) => {
    csrfToken = token
    csrfRequest = null
    return token
  })
  return csrfRequest
}

export function resetCsrfToken(): void {
  csrfToken = null
  csrfRequest = null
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

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? 'GET'
  const headers: Record<string, string> = { Accept: 'application/json', ...options.headers }
  if (options.body !== undefined) headers['Content-Type'] = 'application/json'
  if (method !== 'GET') headers['X-XSRF-TOKEN'] = await ensureCsrfToken()

  const send = () =>
    fetch(buildUrl(path, options.query), {
      method,
      headers,
      credentials: 'include',
      body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
      signal: options.signal,
    })

  let response = await send()

  // A stale antiforgery token can be rotated by the server; refresh once and retry.
  if (method !== 'GET' && response.status === 400) {
    const clone = response.clone()
    const body = (await clone.json().catch(() => ({}))) as ProblemDetails
    if (body.code === 'antiforgery_invalid') {
      resetCsrfToken()
      headers['X-XSRF-TOKEN'] = await ensureCsrfToken()
      response = await send()
    }
  }

  return parse<T>(response)
}

export async function apiBlob(path: string, query?: Record<string, unknown>): Promise<Blob> {
  const response = await fetch(buildUrl(path, query), {
    credentials: 'include',
    headers: { Accept: 'text/csv' },
  })
  if (!response.ok) {
    const text = await response.text()
    const json = text ? (JSON.parse(text) as ProblemDetails) : undefined
    throw new ApiError({ ...(json ?? {}), status: response.status })
  }
  return response.blob()
}
