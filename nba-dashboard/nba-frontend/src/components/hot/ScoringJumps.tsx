import { Link } from "react-router-dom"
import { Club } from "@/components/paper/TeamMark"
import { signed } from "@/lib/format"
import { playerPath } from "@/lib/links"
import type { ScoringJump } from "@/types"

export default function ScoringJumps({ players, window }: { players: ScoringJump[]; window: number }) {
  const largest = players[0]?.ptsDelta ?? 0
  return (
    <table className="ledger jumps">
      <caption className="sr-only">Points per game over the last {window} appearances against earlier appearances this season, largest gain first</caption>
      <thead><tr><th scope="col">Player</th><th scope="col">Earlier</th><th scope="col">Last {window}</th><th scope="col">Change</th></tr></thead>
      <tbody>
        {players.map(player => (
          <tr key={player.playerId}>
            <th scope="row"><Link to={playerPath(player.playerId, player.playerName)}><Club id={player.team.id} label={player.playerName} /></Link></th>
            <td>{player.baselinePtsAvg.toFixed(1)}</td>
            <td>{player.ptsAvg.toFixed(1)}</td>
            <td className="strong"><span style={{ ["--share" as string]: `${(100 * player.ptsDelta) / (largest || 1)}%` }}>{player.ptsDelta ? signed(player.ptsDelta) : "+<0.1"}</span></td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}
