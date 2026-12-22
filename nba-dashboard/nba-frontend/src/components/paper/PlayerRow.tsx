import type { ReactNode } from "react"
import { Link } from "react-router-dom"
import { TEAM_INFO } from "../../data/teams"
import type { PlayerRef } from "../../lib/recent-players"
import Icon from "./Icon"
import Portrait from "./Portrait"

type Props = { player: PlayerRef; to?: string; onPick?: () => void; children?: ReactNode }

/** One player in a list: a link with `to`, a button with `onPick`. */
export default function PlayerRow({ player, to, onPick, children }: Props) {
  const body = (
    <>
      <Portrait name={player.name} teamId={player.teamId} />
      <span>{player.name}<small>{[player.teamId === null ? null : TEAM_INFO[player.teamId]?.fullName, player.position].filter(Boolean).join(" · ") || "No current team"}</small></span>
      {children ?? <Icon name="right" />}
    </>
  )
  return to
    ? <Link data-result className="row-link" to={to}>{body}</Link>
    : <button type="button" data-result className="row-link" onClick={onPick}>{body}</button>
}
