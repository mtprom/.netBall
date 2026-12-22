import type { ReactNode } from "react"
import { Link } from "react-router-dom"
import { PROPOSED } from "../../api/pending"
import { gamePath } from "../../lib/links"

type Props = { game: { id: string; visitorTeamId: number; homeTeamId: number }; children: ReactNode; onClick?: () => void; label?: string }

/**
 * A final score that opens its game page. Today's API can only load a team's latest meetings,
 * so scores from the archive stay plain text until the game endpoint exists.
 */
export default function GameLink({ game, children, onClick, label }: Props) {
  if (!PROPOSED) return <>{children}</>
  return <Link className="score-link" to={gamePath(game)} onClick={onClick} aria-label={label}>{children}</Link>
}
