// jsdom does not implement matchMedia, which PrimeVue components use for responsive behaviour.
// Plain functions (not vi.fn) so that vi.restoreAllMocks() in tests cannot clear this stub.
// jsdom does not implement ResizeObserver, which PrimeVue TabList/ScrollPanel use.
if (!('ResizeObserver' in globalThis)) {
  class ResizeObserverStub {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  }
  ;(globalThis as unknown as { ResizeObserver: unknown }).ResizeObserver = ResizeObserverStub
}

if (!window.matchMedia) {
  window.matchMedia = ((query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addListener: () => {},
    removeListener: () => {},
    addEventListener: () => {},
    removeEventListener: () => {},
    dispatchEvent: () => false,
  })) as unknown as typeof window.matchMedia
}

// jsdom does not always expose localStorage (it depends on the document origin), so provide one.
let hasLocalStorage = false
try {
  hasLocalStorage =
    typeof globalThis.localStorage !== 'undefined' && globalThis.localStorage !== null
} catch {
  hasLocalStorage = false
}

if (!hasLocalStorage) {
  const store = new Map<string, string>()
  const stub = {
    getItem: (key: string): string | null => store.get(key) ?? null,
    setItem: (key: string, value: string): void => {
      store.set(key, String(value))
    },
    removeItem: (key: string): void => {
      store.delete(key)
    },
    clear: (): void => {
      store.clear()
    },
    key: (index: number): string | null => Array.from(store.keys())[index] ?? null,
    get length(): number {
      return store.size
    },
  }
  Object.defineProperty(globalThis, 'localStorage', {
    value: stub,
    configurable: true,
    writable: true,
  })
}
