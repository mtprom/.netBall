import { surname } from "./form"
import { fold, plural } from "./format"

export type Pair<T> = [T, T]

/**
 * Keeps each player in the request slot they already hold, so swapping sides or
 * changing one player never reloads the other.
 */
export function settle(slots: Pair<number | null>, wanted: Pair<number | null>): Pair<number | null> {
  const kept = slots.map(id => (id !== null && wanted.includes(id) ? id : null)) as Pair<number | null>
  for (const id of wanted) {
    if (id !== null && !kept.includes(id)) kept[kept.indexOf(null)] = id
  }
  return kept
}

/** Last names, or full names when both players share one. */
export function shortNames([a, b]: Pair<string>): Pair<string> {
  const names: Pair<string> = [surname(a), surname(b)]
  return fold(names[0]) === fold(names[1]) ? [a, b] : names
}

export type Difference = { amount: string; leader: 0 | 1 | null }

/** Works from the printed averages, so the difference always matches the two numbers beside it. */
export function difference([a, b]: Pair<number>): Difference {
  const tenths = Math.round(a * 10) - Math.round(b * 10)
  return { amount: (Math.abs(tenths) / 10).toFixed(1), leader: tenths === 0 ? null : tenths > 0 ? 0 : 1 }
}

/** Says how many games the averages cover, and says it for each player when the counts differ. */
export function sampleText([a, b]: Pair<number>, names: Pair<string>): string {
  const last = (count: number) => (count === 1 ? "one appearance" : `last ${count} appearances`)
  return a === b
    ? `over ${a === 1 ? "one appearance each" : `the ${last(a)}`}`
    : `with ${plural(a, "appearance")} for ${names[0]} and ${b.toLocaleString("en-US")} for ${names[1]}`
}
