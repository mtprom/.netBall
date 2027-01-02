/** A finished game as the paper prints it. `gameDate` is the provider's game date, not the tipoff instant. */
export type Result = {
  id: string
  gameDate: string
  status: string
  homeTeamId: number
  visitorTeamId: number
  homeScore: number
  visitorScore: number
  overtimes: number | null
}

export type Evidence = {
  title: string
  /** Scope and sample size in plain words. */
  sample: string
  columns: string[]
  rows: (string | number)[][]
  /** Column to emphasize, counted from zero. */
  strong: number | null
}

export type Story = {
  id: string
  place: string
  headline: string
  deck: string
  body: string[]
  game: Result | null
  /** The printed score, for games without team identities. */
  resultText: string
  gameId: string
  teamId: number | null
  playerId: number | null
  playerName: string | null
  figure: { value: string; label: string } | null
  split: { label: string; value: number }[] | null
  /** The scoring chart discovery chose, with every verified appearance oldest first through this game. */
  art: { graphic: "breakout" | "drop" | "run"; scores: number[] } | null
  evidence: Evidence | null
  related: string[]
  sources: string[]
  /** The most recent earlier regular-season game like this one. Editions from before this line existed have none. */
  lastTime?: string | null
}

export type Paper = {
  edition: string
  gameDate: string
  status: "complete" | "limited"
  reason: string | null
  reconstructed: boolean
  note: string | null
  /** What was known about the game date's schedule at the cutoff. A failed feed never proves a quiet day. */
  schedule: "played" | "confirmedEmpty" | "unconfirmed"
  stories: Story[]
  /** Printed finals for a limited edition. */
  finals: string[]
  /** One big game from this date in an earlier year. It can come with any edition. */
  onThisDay: Story | null
  readingRoom?: Story[]
  /**
   * One story for each team that played and has none in `stories` or `readingRoom`. Null when the slate wasn't fully
   * checked, or in a file from before team editions, so a missing team proves nothing.
   */
  teamStories: Story[] | null
}

export type SlateResults = {
  gameDate: string
  coverage: "complete" | "partial" | "unknown"
  expected: number | null
  updatedAt: string | null
  games: Result[]
}
