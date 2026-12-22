import { Link } from "react-router-dom"
import type { Result } from "../../types/daily"
import { formatDay } from "../../lib/format"
import { gamePath, teamPath } from "../../lib/links"
import Dialog from "../paper/Dialog"
import Icon from "../paper/Icon"
import { Club } from "../paper/TeamMark"
import { finalLabel, winnerLine } from "./results"

export default function ResultDialog({ game, onClose }: { game: Result; onClose: () => void }) {
  const rows = [[game.visitorTeamId, game.visitorScore], [game.homeTeamId, game.homeScore]]
  return (
    <Dialog title={finalLabel(game)} onClose={onClose}>
      <p className="kicker">{formatDay(game.gameDate, { weekday: "long", month: "long", day: "numeric", year: "numeric" })}</p>
      <p className="copy">{winnerLine(game)}</p>
      <ul className="rows border-t">
        {rows.map(([id, score]) => (
          <li key={id}>
            <Link to={teamPath(id)} className="row-link result-row" onClick={onClose}><Club id={id} size={30} /><b>{score}</b><small>Team history</small><Icon name="right" /></Link>
          </li>
        ))}
      </ul>
      <p className="mt-5 flex flex-wrap gap-2.5">
        <Link to={gamePath(game)} className="primary" onClick={onClose}>Open the game <Icon name="right" /></Link>
        <Link to="/standings" className="secondary" onClick={onClose}>League standings</Link>
      </p>
    </Dialog>
  )
}
