// Loaded on demand by usePortrait, so pages without portraits never carry this list.
// tools/portraits writes both the pictures and portraits.json.
import records from "./portraits.json"

export type Portrait = {
  name: string
  author: string
  year: number | null
  licence: string
  licenceUrl: string | null
  sourceUrl: string
  image: string
}

const files = import.meta.glob<string>("../assets/portraits/[0-9]*.webp", { eager: true, query: "?url", import: "default" })
const credits = records as Partial<Record<string, Omit<Portrait, "image">>>

/** A portrait needs both its picture and its credit. Without either, the player gets a jersey. */
export function portraitOf(playerId: number): Portrait | null {
  const credit = credits[playerId]
  const image = (files as Partial<typeof files>)[`../assets/portraits/${playerId}.webp`]
  return credit && image ? { ...credit, image } : null
}
