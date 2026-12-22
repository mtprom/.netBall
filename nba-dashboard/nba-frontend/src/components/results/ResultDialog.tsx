import { Link } from "react-router-dom"
import type { Result } from "../../types/daily"
import { formatDay } from "../../lib/format"
import { teamPath } from "../../lib/links"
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
      <Link to="/standings" className="primary mt-5" onClick={onClose}>League standings <Icon name="right" /></Link>
    </Dialog>
  )
}
