import { useEffect, useState } from "react"
import type { Portrait } from "@/data/portraits"

/** A player's portrait: undefined while loading, null when there is none or its picture fails. */
export function usePortrait(playerId: number | null): [portrait: Portrait | null | undefined, onLost: () => void] {
  const [found, setFound] = useState<{ id: number; portrait: Portrait | null } | null>(null)
  useEffect(() => {
    if (playerId === null) return
    let current = true
    import("@/data/portraits").then(
      ({ portraitOf }) => { if (current) setFound({ id: playerId, portrait: portraitOf(playerId) }) },
      () => { if (current) setFound({ id: playerId, portrait: null }) },
    )
    return () => { current = false }
  }, [playerId])
  return [
    found && found.id === playerId ? found.portrait : undefined,
    () => { if (playerId !== null) setFound({ id: playerId, portrait: null }) },
  ]
}
