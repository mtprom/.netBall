import type { ReactNode } from "react"
import { Link } from "react-router-dom"
import { gamePath } from "../../lib/links"

type Props = { game: { id: string; visitorTeamId: number; homeTeamId: number }; children: ReactNode; onClick?: () => void; label?: string }

export default function GameLink({ game, children, onClick, label }: Props) {
  return <Link className="score-link" to={gamePath(game)} onClick={onClick} aria-label={label}>{children}</Link>
}
