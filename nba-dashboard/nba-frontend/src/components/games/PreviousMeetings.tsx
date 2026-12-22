import { Link } from "react-router-dom"
import { Club } from "@/components/paper/TeamMark"
import { formatDay } from "@/lib/format"
import { gamePath } from "@/lib/links"
import { nickname, shortName } from "@/lib/slate"
import type { MatchupHistory } from "@/types"

export default function PreviousMeetings({ matchup }: { matchup: MatchupHistory }) {
  const { games, team, opponent, teamWins, opponentWins } = matchup
  const [leader, most, least] = teamWins >= opponentWins ? [team, teamWins, opponentWins] : [opponent, opponentWins, teamWins]
  return (
    <>
      <p className="copy">
        {games.length === 1 ? `The ${nickname(leader)} won the only meeting on record.`
          : most === least ? `The last ${games.length} meetings are split ${most}–${least}.`
          : least === 0 ? `The ${nickname(leader)} won all of the last ${games.length} meetings.`
          : `The ${nickname(leader)} lead the last ${games.length} meetings ${most}–${least}.`}
      </p>
      <table className="ledger meetings">
        <thead><tr><th scope="col">Date</th><th scope="col">Matchup</th><th scope="col">Score</th><th scope="col">Winner</th></tr></thead>
        <tbody>
          {games.map(({ game, homeTeam, visitorTeam }) => {
            const winner = game.homeScore > game.visitorScore ? homeTeam : visitorTeam
            return (
              <tr key={game.id}>
                <th scope="row" className="date">{formatDay(game.date)}</th>
                <td>{shortName(visitorTeam)} <span className="muted">at</span> {shortName(homeTeam)}</td>
                <td className="nowrap"><Link className="score-link" to={gamePath(game)} aria-label={`${shortName(visitorTeam)} ${game.visitorScore}, ${shortName(homeTeam)} ${game.homeScore}. Open the game`}>{game.visitorScore}–{game.homeScore}</Link></td>
                <td><Club id={winner.id} label={shortName(winner)} size={20} /></td>
              </tr>
            )
          })}
        </tbody>
      </table>
    </>
  )
}
