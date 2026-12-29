import Jersey from "@/components/paper/Jersey"
import type { Portrait } from "@/data/portraits"
import { getTeamTone, INK, PAPER } from "@/data/teams"
import type { PlayerHistoryPlayer } from "@/types/player-history"

type Props = {
  player: PlayerHistoryPlayer
  /** Undefined while it loads, null when the player has none. */
  portrait: Portrait | null | undefined
  onLost: () => void
}

/** A player's newsprint portrait on their team color, or their jersey when there is no photo. */
export default function PlayerArt({ player, portrait, onLost }: Props) {
  const { ground, text } = player.currentTeamId === null ? { ground: INK, text: PAPER } : getTeamTone(player.currentTeamId)
  return (
    <div className="player-art" style={{ background: ground, color: text }}>
      <div className="player-print">
        {portrait ? <img key={portrait.image} src={portrait.image} alt={`Portrait of ${player.playerName}`} width={640} height={640} decoding="async" onError={onLost} />
          : portrait === null && <Jersey name={player.playerName} number={player.jerseyNumber} ground={ground} shade={text === PAPER ? "light" : "dark"} />}
      </div>
      {!player.isActive && <p>Inactive</p>}
    </div>
  )
}

/** The credit each photo's license asks for, or a line that says why there is a jersey. */
export function ArtCredit({ portrait }: { portrait: Portrait | null | undefined }) {
  if (portrait === undefined) return <p className="art-credit">&nbsp;</p>
  if (portrait === null) return <p className="art-credit">Drawn jersey. No photo yet.</p>
  const { author, year, licence, licenceUrl, sourceUrl } = portrait
  return (
    <p className="art-credit">
      <a href={sourceUrl} target="_blank" rel="noreferrer">Photo{year && ` (${year})`}: {author}</a>,{" "}
      {licenceUrl ? <a href={licenceUrl} target="_blank" rel="noreferrer">{licence}</a> : licence}. Cut out and printed as newsprint.
    </p>
  )
}
