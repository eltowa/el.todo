import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiRequest, resetCsrfToken } from './client'

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

describe('api client', () => {
  afterEach(() => {
    resetCsrfToken()
    vi.restoreAllMocks()
  })

  it('fetches an antiforgery token and sends it on mutations', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(jsonResponse({ token: 'abc' }))
      .mockResolvedValueOnce(jsonResponse({ ok: true }))
    vi.stubGlobal('fetch', fetchMock)

    const result = await apiRequest<{ ok: boolean }>('/todos', {
      method: 'POST',
      body: { title: 'x' },
    })

    expect(result.ok).toBe(true)
    expect(fetchMock).toHaveBeenCalledTimes(2)
    const [, init] = fetchMock.mock.calls[1]
    expect((init.headers as Record<string, string>)['X-XSRF-TOKEN']).toBe('abc')
    expect(init.credentials).toBe('include')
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
