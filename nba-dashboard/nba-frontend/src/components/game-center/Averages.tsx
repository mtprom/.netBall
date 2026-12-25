import { abbr } from "@/components/results/results"
import { daysOff, streakOf } from "@/lib/slate"
import type { StandingsEntry, TeamAverages } from "@/types"

type Props = {
  /** Visitor, then home. */
  ids: [number, number]
  averages: TeamAverages[]
  /** Current standings. Leave out for a game that is over, because they already include it. */
  standings?: StandingsEntry[]
  day: string
  caption: string
}

const dash = (text: string | undefined) => text?.replace("-", "–")

/** How two teams compare going into a game. Rows without a value for either team are left out. */
export default function Averages({ ids, averages, standings = [], day, caption }: Props) {
  const means = ids.map(id => averages.find(row => row.teamId === id && row.gamesPlayed > 0))
  const rows = ids.map(id => standings.find(row => row.team.id === id))
  const pair = (read: (index: number) => string | null | undefined) => [read(0), read(1)]
  const mean = (key: "points" | "allowed" | "rebounds" | "assists") => pair(i => means[i]?.[key]?.toFixed(1))
  const facts = [
    { label: "Record", values: pair(i => { const row = rows[i] ?? means[i]; return row && `${row.wins}–${row.losses}` }) },
    { label: "Points", values: mean("points") },
    { label: "Allowed", values: mean("allowed") },
    { label: "Rebounds", values: mean("rebounds") },
    { label: "Assists", values: mean("assists") },
    { label: "Last 10 games", values: pair(i => dash(rows[i]?.last10)) },
    { label: "Streak", values: pair(i => { const run = streakOf(rows[i]?.streak); return run && `${run.won ? "Won" : "Lost"} ${run.length}` }) },
    { label: "Days of rest", values: pair(i => { const days = daysOff(means[i]?.lastPlayed, day); return days === null ? null : String(days) }) },
  ].filter(fact => fact.values.some(Boolean))
  if (!facts.length) return <p className="copy muted">No records or averages are available for these teams.</p>

  return (
    <table className="ledger averages">
      <caption className="sr-only">{caption}</caption>
      <thead><tr><th scope="col">Measure</th>{ids.map(id => <th scope="col" key={id}>{abbr(id)}</th>)}</tr></thead>
      <tbody>{facts.map(({ label, values }) => <tr key={label}><th scope="row">{label}</th><td>{values[0] || "–"}</td><td>{values[1] || "–"}</td></tr>)}</tbody>
    </table>
  )
}
