import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import GameLink from "@/components/results/GameLink"
import TeamMark from "@/components/paper/TeamMark"
import { formatPlayerHistoryDate, playerScore } from "@/data/player-history"
import { TEAM_INFO } from "@/data/teams"
import { percent, signed } from "@/lib/format"
import type { PlayerHistoryHighlightGame, PlayerHistoryHighlights } from "@/types/player-history"

const HIGHLIGHTS: { key: keyof PlayerHistoryHighlights; label: string; value: (game: PlayerHistoryHighlightGame) => string }[] = [
  { key: "highestPoints", label: "Most points", value: game => String(game.points) },
  { key: "highestRebounds", label: "Most rebounds", value: game => String(game.rebounds) },
  { key: "highestAssists", label: "Most assists", value: game => String(game.assists) },
  { key: "bestEfficiency", label: "Best true shooting", value: game => (game.tsPct === null ? "–" : percent(game.tsPct)) },
  { key: "worstShooting", label: "Lowest field goal rate", value: game => `${percent(game.fieldGoalPct)} (${game.fieldGoalsMade} of ${game.fieldGoalsAttempted})` },
  { key: "bestPlusMinus", label: "Best plus-minus", value: game => signed(game.plusMinus, 0) },
  { key: "worstPlusMinus", label: "Lowest plus-minus", value: game => signed(game.plusMinus, 0) },
]

export default function PlayerBestWorstPanel({ highlights }: { highlights: PlayerHistoryHighlights }) {
  return (
    <Card>
      <CardHeader><CardTitle>Best and worst nights</CardTitle></CardHeader>
      <CardContent className="scroll-x">
        <table className="ledger">
          <thead><tr><th scope="col">Mark</th><th scope="col">Value</th><th scope="col" className="left">Opponent</th><th scope="col">Result</th><th scope="col">Date</th></tr></thead>
          <tbody>{HIGHLIGHTS.map(({ key, label, value }) => {
            const game = highlights[key]
            return (
              <tr key={key}>
                <th scope="row">{label}</th>
                {game ? <>
                  <td className="strong nowrap">{value(game)}</td>
                  <td className="left nowrap"><span className="club"><TeamMark id={game.opponentTeamId} size={20} />{game.isHome ? "" : "@ "}{TEAM_INFO[game.opponentTeamId]?.abbreviation ?? "NBA"}</span></td>
                  <td className="nowrap"><GameLink game={{ id: game.gameId, visitorTeamId: game.awayTeamId, homeTeamId: game.homeTeamId }}>{playerScore(game)}</GameLink></td>
                  <td className="date">{formatPlayerHistoryDate(game.date)}</td>
                </> : <td colSpan={4} className="muted">No qualifying game</td>}
              </tr>
            )
          })}</tbody>
        </table>
      </CardContent>
    </Card>
  )
}
