import { Link } from "react-router-dom"
import TeamMark from "@/components/paper/TeamMark"
import { teamPath } from "@/lib/links"
import { daysOff, longName, nickname, slateDay, streakOf } from "@/lib/slate"
import type { StandingsEntry, Team, TeamAverages, UpcomingGame } from "@/types"

const METERS = [
  { key: "points", label: "Points per game" },
  { key: "allowed", label: "Points allowed per game" },
  { key: "rebounds", label: "Rebounds per game" },
  { key: "assists", label: "Assists per game" },
] as const

type Props = { entry: UpcomingGame; standings: StandingsEntry[]; averages: TeamAverages[]; pending: boolean }

export default function HeadToHead({ entry, standings, averages, pending }: Props) {
  const teams = [entry.visitorTeam, entry.homeTeam]
  const day = slateDay(entry)
  const rows = teams.map(team => standings.find(row => row.team.id === team.id))
  const means = teams.map(team => averages.find(row => row.teamId === team.id && row.gamesPlayed > 0))
  const both = means[0] && means[1]

  const rest = (index: number) => {
    const days = daysOff(means[index]?.lastPlayed, day)
    return days === null ? null : String(days)
  }
  const streak = (row?: StandingsEntry) => {
    const run = streakOf(row?.streak)
    return run && `${run.won ? "Won" : "Lost"} ${run.length}`
  }
  const facts = [
    { label: "Last 10 games", values: rows.map(row => row?.last10.replace("-", "–")) },
    { label: "Current streak", values: rows.map(streak) },
    // Home and road records say little about a game on a neutral floor.
    ...(entry.game.neutralSite ? [] : [{ label: "Road record, home record", values: [rows[0]?.awayRecord.replace("-", "–"), rows[1]?.homeRecord.replace("-", "–")] }]),
    { label: "Days of rest", values: [rest(0), rest(1)] },
  ].filter(fact => fact.values.some(Boolean))

  const combatant = (team: Team, index: number) => {
    const record = rows[index] ?? means[index]
    return (
      <div className="combat">
        <TeamMark id={team.id} size={74} />
        <h3><Link to={teamPath(team.id)}>{longName(team)}</Link></h3>
        <b>{record ? `${record.wins}–${record.losses}` : "Record unavailable"}</b>
      </div>
    )
  }

  return (
    <div className="versus">
      {combatant(teams[0], 0)}
      <div className="tale">
        <table>
          <caption className="sr-only">{nickname(teams[0])} and {nickname(teams[1])} compared</caption>
          <colgroup><col className="edge" /><col /><col className="edge" /></colgroup>
          <thead className="sr-only"><tr><th scope="col">{nickname(teams[0])}</th><th scope="col">Measure</th><th scope="col">{nickname(teams[1])}</th></tr></thead>
          {both && (
            <tbody>
              {METERS.map(({ key, label }) => {
                const [a, b] = [means[0]![key], means[1]![key]]
                return (
                  <tr key={key} className="metered" style={{ ["--share" as string]: `${a + b > 0 ? (a / (a + b)) * 100 : 50}%` }}>
                    <td>{a.toFixed(1)}</td><th scope="row">{label}</th><td>{b.toFixed(1)}</td>
                  </tr>
                )
              })}
            </tbody>
          )}
          {facts.length > 0 && (
            <tbody className="facts">
              {facts.map(({ label, values }) => <tr key={label}><td>{values[0] || "–"}</td><th scope="row">{label}</th><td>{values[1] || "–"}</td></tr>)}
            </tbody>
          )}
        </table>
        {pending && <p className="muted">Scoring, rebounding and assist averages aren’t available yet.</p>}
      </div>
      {combatant(teams[1], 1)}
    </div>
  )
}
