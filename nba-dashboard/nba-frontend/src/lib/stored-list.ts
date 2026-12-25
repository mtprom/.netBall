import { useSyncExternalStore } from "react"

/** A short list kept in this browser and shared between tabs. Entries that fail `valid` are dropped. */
export function storedList<T>(key: string, valid: (value: unknown) => value is T) {
  const none: T[] = []
  const listeners = new Set<() => void>()
  let cache: T[] | null = null

  function read(): T[] {
    if (cache) return cache
    try {
      const stored: unknown = JSON.parse(localStorage.getItem(key) ?? "[]")
      cache = Array.isArray(stored) ? stored.filter(valid) : none
    } catch {
      cache = none
    }
    return cache
  }

  /** Returns false when the browser refuses storage, so callers never claim a save that will not survive a reload. */
  function write(items: T[], requireStorage = false): boolean {
    let persisted = true
    try {
      localStorage.setItem(key, JSON.stringify(items))
    } catch {
      if (requireStorage) return false
      persisted = false
    }
    cache = items
    listeners.forEach(notify => notify())
    return persisted
  }

  function subscribe(notify: () => void) {
    const refresh = (event: StorageEvent) => {
      if (event.key === key || event.key === null) {
        cache = null
        notify()
      }
    }
    listeners.add(notify)
    window.addEventListener("storage", refresh)
    return () => {
      listeners.delete(notify)
      window.removeEventListener("storage", refresh)
    }
  }

  return { read, write, useList: () => useSyncExternalStore(subscribe, read, () => none) }
}
