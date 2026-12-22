import { Link } from "react-router-dom"
import type { StandingsEntry, UpcomingGame } from "../../types"
import { chicagoDate } from "../../lib/format"
import Icon from "../paper/Icon"
import { Club } from "../paper/TeamMark"

const time = new Intl.DateTimeFormat("en-US", { timeZone: "America/Chicago", hour: "numeric", minute: "2-digit" })

/** Midnight Eastern is the schedule feed's marker for a tipoff that has not been set. */
export function tipoff(date: string): string | null {
  const instant = new Date(/Z|[+-]\d\d:\d\d$/.test(date) ? date : `${date}Z`)
  const eastern = new Intl.DateTimeFormat("en-GB", { timeZone: "America/New_York", hour: "2-digit", minute: "2-digit" }).format(instant)
  return Number.isNaN(instant.getTime()) || eastern === "00:00" ? null : `${time.format(instant)} CT`
}

export default function Tonight({ games, standings }: { games: UpcomingGame[]; standings: StandingsEntry[] }) {
  const today = chicagoDate()
  const record = (id: number) => standings.find(row => row.team.id === id)
  const slate = games.filter(({ game }) => chicagoDate(new Date(game.date)) === today || tipoff(game.date) === null)
  if (slate.length === 0) return null
  const strength = ({ game }: UpcomingGame) => (record(game.homeTeamId)?.winPct ?? 0) + (record(game.visitorTeamId)?.winPct ?? 0)
  const { game } = [...slate].sort((a, b) => strength(b) - strength(a))[0]
  const side = (id: number) => {
    const row = record(id)
    return <span className="tonight-side"><Club id={id} size={34} />{row && <small>{row.wins}–{row.losses}</small>}</span>
  }
  return (
    <section className="tonight" aria-label="Today’s feature">
      <div>
        <p className="kicker">Today’s feature</p>
        <small>{standings.length ? "Best combined record on the slate" : "First on the slate"}</small>
      </div>
      <p className="tonight-match">{side(game.visitorTeamId)}<i>at</i>{side(game.homeTeamId)}</p>
      <p className="tonight-when"><b>{tipoff(game.date) ?? "Time to be set"}</b>{game.arena && <small>{game.arena}</small>}</p>
      <Link className="link" to={`/games?game=${game.id}`}>All {slate.length} games <Icon name="right" /></Link>
    </section>
  )
}
