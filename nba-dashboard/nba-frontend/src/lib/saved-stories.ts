import { useSyncExternalStore } from "react"

export type SavedStory = { id: string; edition: string; title: string; place: string }

const KEY = "netball.saved-stories.v1"
const EMPTY: SavedStory[] = []
const listeners = new Set<() => void>()
let cache: SavedStory[] | null = null

function valid(value: unknown): value is SavedStory {
  const story = value as SavedStory | null
  return !!story && [story.id, story.edition, story.title, story.place].every(field => typeof field === "string")
}

function read(): SavedStory[] {
  if (cache) return cache
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(KEY) ?? "[]")
    cache = Array.isArray(stored) ? stored.filter(valid) : EMPTY
  } catch {
    cache = EMPTY
  }
  return cache
}

/** Returns false when the browser refuses storage, so callers never claim a save that will not survive a reload. */
export function writeSaved(stories: SavedStory[]): boolean {
  cache = stories
  listeners.forEach(notify => notify())
  try {
    localStorage.setItem(KEY, JSON.stringify(stories))
    return true
  } catch {
    return false
  }
}

function subscribe(notify: () => void) {
  const refresh = (event: StorageEvent) => {
    if (event.key === KEY || event.key === null) {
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

export function useSavedStories(): SavedStory[] {
  return useSyncExternalStore(subscribe, read, () => EMPTY)
}
