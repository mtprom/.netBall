import { useCallback, useEffect, useRef, useState } from "react"
import { Unavailable } from "../api/pending"

export type RequestState = "loading" | "ready" | "error" | "unavailable"
export type Loaded<T> = { data: T | null; state: RequestState; refreshing: boolean; loadedAt: Date | null; retry: () => void }

type Snapshot<T> = { key: string | null; data: T | null; state: RequestState; refreshing: boolean; loadedAt: Date | null }

const RETRY = "netball:retry"

/**
 * Loads data for a key and ignores answers that arrive after the key changes. When a refresh
 * fails, the last good data stays with state "error" so a page can show it and say it is old.
 * One retry, or the connection coming back, reloads every failed request on the page.
 * A null key waits. `every` refreshes in the background while the page is visible.
 */
export function useRequest<T>(key: string | null, load: () => Promise<T>, every?: number): Loaded<T> {
  const [snapshot, setSnapshot] = useState<Snapshot<T>>({ key: null, data: null, state: "loading", refreshing: false, loadedAt: null })
  const loader = useRef(load)
  loader.current = load
  const turn = useRef(0)

  const run = useCallback(async (forKey: string) => {
    const mine = ++turn.current
    setSnapshot(old => old.key === forKey ? { ...old, refreshing: true } : { key: forKey, data: null, state: "loading", refreshing: true, loadedAt: null })
    try {
      const data = await loader.current()
      if (turn.current === mine) setSnapshot({ key: forKey, data, state: "ready", refreshing: false, loadedAt: new Date() })
    } catch (error) {
      if (turn.current === mine) setSnapshot(old => ({ ...old, state: error instanceof Unavailable ? "unavailable" : "error", refreshing: false }))
    }
  }, [])

  useEffect(() => {
    if (key === null) return
    void run(key)
    const timer = every ? window.setInterval(() => { if (!document.hidden) void run(key) }, every) : undefined
    return () => { turn.current++; window.clearInterval(timer) }
  }, [key, run, every])

  const failed = snapshot.state === "error"
  useEffect(() => {
    if (key === null || !failed) return
    const again = () => void run(key)
    window.addEventListener(RETRY, again)
    window.addEventListener("online", again)
    return () => {
      window.removeEventListener(RETRY, again)
      window.removeEventListener("online", again)
    }
  }, [key, run, failed])

  const current = snapshot.key === key && key !== null
  return {
    data: current ? snapshot.data : null,
    state: current ? snapshot.state : "loading",
    refreshing: current ? snapshot.refreshing : true,
    loadedAt: current ? snapshot.loadedAt : null,
    retry: () => {
      // Partial and stale responses can be successful. Refresh this one plus any failures.
      if (current && !failed && !snapshot.refreshing) void run(key)
      window.dispatchEvent(new Event(RETRY))
    },
  }
}
