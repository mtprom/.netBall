import { useCallback, useRef, type ReactNode } from "react"
import Icon from "./Icon"

type Props = { title: string; children?: ReactNode; onRetry?: () => void; busy?: boolean; action?: ReactNode; level?: 1 | 2 | 3 }

/** A full-width message for a failed, empty or pending section. */
export function Message({ title, children, onRetry, busy, action, level = 3 }: Props) {
  const Heading = `h${level}` as "h1" | "h2" | "h3"
  const box = useRetryFocus()
  return (
    <div ref={box} className="state" role={onRetry ? "alert" : "status"}>
      <Icon name={onRetry ? "warning" : "paper"} />
      <Heading>{title}</Heading>
      {children && <p className="copy">{children}</p>}
      {onRetry && <button type="button" className="primary" aria-disabled={busy} onClick={() => { if (!busy) onRetry() }}>{busy ? "Trying again…" : "Try again"} <Icon name="retry" /></button>}
      {action}
    </div>
  )
}

/** A one-line note above content that is present but incomplete or old. */
export function Notice({ children, onRetry, busy }: { children: ReactNode; onRetry?: () => void; busy?: boolean }) {
  return (
    <div ref={useRetryFocus()} className="notice" role="status">
      <Icon name="info" />
      <span>{children}</span>
      {onRetry && <button type="button" className="link" aria-disabled={busy} onClick={() => { if (!busy) onRetry() }}>{busy ? "Refreshing…" : "Refresh"}</button>}
    </div>
  )
}

export function Bones({ rows = 5, height = 44, label = "Loading" }: { rows?: number; height?: number; label?: string }) {
  return (
    <div role="status" className="grid gap-2.5">
      <span className="sr-only">{label}</span>
      {Array.from({ length: rows }, (_, i) => <div key={i} className="bone" style={{ height }} />)}
    </div>
  )
}

function useRetryFocus() {
  const box = useRef<HTMLDivElement | null>(null)
  // React detaches the ref before removing the focused retry button.
  return useCallback((element: HTMLDivElement | null) => {
    if (!element && box.current?.contains(document.activeElement)) {
      document.querySelector("main")?.focus({ preventScroll: true })
    }
    box.current = element
  }, [])
}
