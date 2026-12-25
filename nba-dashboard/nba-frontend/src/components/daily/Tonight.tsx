import { Link } from "react-router-dom"
import type { StandingsEntry, Team, UpcomingGame } from "../../types"
import { chicagoDate } from "../../lib/format"
import { featured, nickname, slateDay, whenText } from "../../lib/slate"
import Icon from "../paper/Icon"
import { Club } from "../paper/TeamMark"

export default function Tonight({ games, standings }: { games: UpcomingGame[]; standings: StandingsEntry[] }) {
  const today = chicagoDate()
  const slate = games.filter(entry => slateDay(entry) === today)
  const pick = featured(slate, standings)
  if (!pick) return null
  const complete = slate.every(({ game }) => [game.homeTeamId, game.visitorTeamId].every(id => standings.some(row => row.team.id === id)))
  const { game } = pick
  const side = (team: Team) => {
    const row = standings.find(entry => entry.team.id === team.id)
    return <span className="tonight-side"><Club id={team.id} label={nickname(team)} size={34} />{row && <small>{row.wins}–{row.losses}</small>}</span>
  }
  return (
    <section className="tonight" aria-label="Today’s feature">
      <div>
        <p className="kicker">Today’s feature</p>
        <small>{complete ? "Best combined record on the slate" : "From today’s slate"}</small>
      </div>
      <p className="tonight-match">{side(pick.visitorTeam)}<i>{game.neutralSite ? "vs." : "at"}</i>{side(pick.homeTeam)}</p>
      <p className="tonight-when"><b>{whenText(pick)}</b>{game.arena && <small>{game.arena}</small>}</p>
      <Link className="link" to={`/games?game=${game.id}`}>{slate.length === 1 ? "Preview" : `All ${slate.length} games`} <Icon name="right" /></Link>
    </section>
  )
}
