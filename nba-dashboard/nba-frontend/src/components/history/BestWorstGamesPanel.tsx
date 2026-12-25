import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { formatDay } from "@/lib/format"
import type { BestWorstGames, HistoryGame } from "@/types/history"
import { abbrIn, ArchiveScore, marginOf } from "./GameLogPanel"

const total = (game: HistoryGame) => `${game.homeScore + game.awayScore} in all`
const margin = (game: HistoryGame) => `By ${marginOf(game)}`

export default function BestWorstGamesPanel({ data }: { data: BestWorstGames }) {
  const rows: [string, HistoryGame | null, (game: HistoryGame) => string][] = [
    ["Largest win", data.largestWin, margin],
    ["Largest loss", data.largestLoss, margin],
    ["Highest scoring", data.highestScoringGame, total],
    ["Lowest scoring", data.lowestScoringGame, total],
  ]
  return (
    <Card>
      <CardHeader>
        <CardTitle>Extremes</CardTitle>
        <small>The widest margins and the most and fewest combined points</small>
      </CardHeader>
      <CardContent>
        <table className="ledger extremes">
          <thead className="sr-only"><tr><th scope="col">Record</th><th scope="col">Game</th><th scope="col">Points</th></tr></thead>
          <tbody>{rows.map(([label, game, points]) => (
            <tr key={label}>
              <th scope="row">{label}{game && <small>{formatDay(game.date)}</small>}</th>
              <td className="nowrap">{game ? <>{abbrIn(game.awayTeamId, game.seasonYear)} <b><ArchiveScore game={game} /></b> {abbrIn(game.homeTeamId, game.seasonYear)}</> : "None"}</td>
              <td className="strong nowrap">{game && points(game)}</td>
            </tr>
          ))}</tbody>
        </table>
      </CardContent>
    </Card>
  )
}
