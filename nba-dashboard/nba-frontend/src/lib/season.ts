export const FIRST_SEASON = 1996

/** Season start year for a calendar day. Tipoff is in October, so spring belongs to the previous year. */
export function seasonOf(date = new Date()): number {
  const [year, month] = new Intl.DateTimeFormat("sv-SE", { timeZone: "America/New_York" }).format(date).split("-").map(Number)
  return month >= 10 ? year : year - 1
}

export function seasonLabel(year: number): string {
  return `${year}–${String((year + 1) % 100).padStart(2, "0")}`
}

export function seasonYears(from: number, to: number): number[] {
  return Array.from({ length: Math.max(0, to - from + 1) }, (_, i) => from + i)
}

/** Reads a season from a URL value, falling back when it is missing or outside the archive. */
export function parseSeason(value: string | null, fallback: number): number {
  const year = Number(value)
  return value && Number.isInteger(year) && year >= FIRST_SEASON && year <= seasonOf() ? year : fallback
}
