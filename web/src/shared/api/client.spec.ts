import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiRequest } from './client'
import { clearAuthTokens, storeAuthTokens } from '@/shared/auth/token'

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

describe('api client', () => {
  afterEach(() => {
    clearAuthTokens()
    vi.restoreAllMocks()
  })

  it('sends a bearer token and omits cookies', async () => {
    storeAuthTokens({ accessToken: 'access-1', refreshToken: 'refresh-1' })
    const fetchMock = vi.fn().mockResolvedValueOnce(jsonResponse({ ok: true }))
    vi.stubGlobal('fetch', fetchMock)

    const result = await apiRequest<{ ok: boolean }>('/todos', {
      method: 'POST',
      body: { title: 'x' },
    })

    expect(result.ok).toBe(true)
    const [, init] = fetchMock.mock.calls[0]
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer access-1')
    expect(init.credentials).toBe('omit')
  })

  it('refreshes once after a 401 and retries the request', async () => {
    storeAuthTokens({ accessToken: 'stale', refreshToken: 'refresh-1' })
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse({ code: 'unauthenticated' }, 401))
      .mockResolvedValueOnce(
        jsonResponse({
          accessToken: 'fresh',
          refreshToken: 'refresh-2',
          expiresAt: '2026-12-05T12:00:00Z',
          persistent: true,
        }),
      )
      .mockResolvedValueOnce(jsonResponse({ ok: true }))
    vi.stubGlobal('fetch', fetchMock)

    const result = await apiRequest<{ ok: boolean }>('/todos')

    expect(result.ok).toBe(true)
    const [, retry] = fetchMock.mock.calls[2]
    expect((retry.headers as Record<string, string>).Authorization).toBe('Bearer fresh')
  })

  it('throws an ApiError with the problem code on failure', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValueOnce(jsonResponse({ code: 'not_found', detail: 'missing' }, 404)),
    )

    await expect(apiRequest('/todos/1')).rejects.toMatchObject({ status: 404, code: 'not_found' })
  })

  it('serializes array query parameters', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(jsonResponse({ items: [] }))
    vi.stubGlobal('fetch', fetchMock)

    await apiRequest('/todos', { query: { status: ['Pending', 'InProgress'], page: 2 } })

    const [url] = fetchMock.mock.calls[0]
    expect(url).toContain('status=Pending')
    expect(url).toContain('status=InProgress')
    expect(url).toContain('page=2')
  })
})
