import { Link } from "react-router-dom"
import PlayerArt, { ArtCredit } from "@/components/compare/PlayerArt"
import Icon from "@/components/paper/Icon"
import TeamMark from "@/components/paper/TeamMark"
import { usePortrait } from "@/hooks/usePortrait"
import type { Loaded } from "@/hooks/useRequest"
import { formatDay } from "@/lib/format"
import { playerPath } from "@/lib/links"
import type { PlayerHistoryGame, PlayerHistoryResponse } from "@/types/player-history"

type Props = {
  request: Loaded<PlayerHistoryResponse> | null
  /** Appearances in the window, oldest first. */
  games: PlayerHistoryGame[]
  onChange: () => void
}

/** One player: portrait or jersey, name and the dates their numbers cover. The button stays mounted so focus survives a change. */
export default function Side({ request, games, onChange }: Props) {
  const player = request?.data?.player
  const teamId = player?.currentTeamId ?? null
  const [portrait, dropPortrait] = usePortrait(player?.playerId ?? null)
  const [first, ...rest] = player?.playerName.split(" ") ?? []
  return (
    <article className="side" aria-busy={request?.state === "loading" || undefined}>
      <div className="side-art">
        {player ? <PlayerArt player={player} portrait={portrait} onLost={dropPortrait} />
          : request?.state === "loading" ? <div className="bone" role="status"><span className="sr-only">Loading player</span></div>
          : <div className="side-blank" />}
        <button type="button" className={player ? "change" : "primary"} onClick={onChange}>
          <Icon name="search" />{player ? <span>Change<span className="sr-only"> {player.playerName}</span></span> : request ? "Change player" : "Choose a player"}
        </button>
      </div>
      {player ? (
        <div className="side-name">
          {teamId !== null && <TeamMark id={teamId} size={41} />}
          <div>
            <p className="kicker">{[player.currentTeamName || "No current team", player.position, player.jerseyNumber && `#${player.jerseyNumber}`].filter(Boolean).join(" / ")}</p>
            <h2><Link to={playerPath(player.playerId, player.playerName)}>{first} <span>{rest.join(" ")}</span></Link></h2>
            <small>{games.length ? span(games) : "No appearances available"}</small>
          </div>
        </div>
      ) : request?.state === "error" ? (
        <div className="side-name" role="alert">
          <div>
            <h2>This player didn’t load.</h2>
            <small>They may not be in the database, or the connection dropped.</small><br />
            <button type="button" className="link" onClick={request.retry}>{request.refreshing ? "Trying again…" : "Try again"} <Icon name="retry" /></button>
          </div>
        </div>
      ) : null}
      {player && <ArtCredit portrait={portrait} />}
    </article>
  )
}

function span(games: PlayerHistoryGame[]): string {
  const [from, to] = [games[0].date, games[games.length - 1].date]
  if (from === to) return formatDay(to)
  const sameYear = from.slice(0, 4) === to.slice(0, 4)
  return `${formatDay(from, sameYear ? { month: "short", day: "numeric" } : undefined)} to ${formatDay(to)}`
}
