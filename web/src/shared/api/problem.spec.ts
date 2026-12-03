import { describe, expect, it } from 'vitest'
import { ApiError, messageFor } from './problem'

describe('problem mapping', () => {
  it('maps a known code to a friendly message', () => {
    expect(messageFor(new ApiError({ status: 404, code: 'not_found' }))).toContain(
      'could not be found',
    )
  })

  it('falls back to the server detail for unknown codes', () => {
    expect(messageFor(new ApiError({ status: 400, code: 'odd_code', detail: 'Nope' }))).toBe('Nope')
  })

  it('carries the correlation id', () => {
    const error = new ApiError({ status: 500, code: 'unexpected', correlationId: 'abc123' })
    expect(error.correlationId).toBe('abc123')
  })
})
