import Dialog from "@/components/paper/Dialog"
import GameLink from "@/components/results/GameLink"
import { opponentOf, RECENT_STATS, type RecentStat } from "@/lib/appearances"
import { playerScore } from "@/data/player-history"
import { formatDay } from "@/lib/format"
import type { PlayerHistoryGame } from "@/types/player-history"

type Props = {
  /** Each player's appearances in the window, oldest first. */
  sides: { name: string; games: PlayerHistoryGame[] }[]
  /** One appearance by position, or null for the whole window. */
  only: number | null
  stat: RecentStat
  onClose: () => void
}

export default function GameLogs({ sides, only, stat, onClose }: Props) {
  return (
    <Dialog wide title={only === null ? "Game logs" : `Game ${only + 1}`} onClose={onClose}>
      {sides.map(({ name, games }) => {
        const rows = games.map((game, index) => ({ game, index })).filter(({ index }) => only === null || index === only).reverse()
        return (
          <section key={name} className="log">
            <h3 className="kicker">{name}</h3>
            {rows.length === 0 ? <p className="copy">{only === null ? "No appearances on record." : `Only ${games.length} in this window.`}</p> : (
              <table className="ledger">
                <caption className="sr-only">{name}, latest appearance first</caption>
                <thead><tr><th scope="col">Game</th><th scope="col" className="left">Result</th>{RECENT_STATS.map(entry => <th scope="col" key={entry.value}><abbr title={entry.title} className="no-underline">{entry.label}</abbr></th>)}</tr></thead>
                <tbody>{rows.map(({ game, index }) => (
                  <tr key={game.gameId}>
                    <th scope="row">G{index + 1} <small className="date">{formatDay(game.date)}</small></th>
                    <td className="left"><span className="nowrap">{opponentOf(game)}</span> <small className="nowrap"><GameLink game={{ id: game.gameId, visitorTeamId: game.awayTeamId, homeTeamId: game.homeTeamId }} onClick={onClose}>{playerScore(game)}</GameLink></small></td>
                    {RECENT_STATS.map(entry => <td key={entry.value} className={entry.value === stat ? "strong" : undefined}>{game[entry.value]}</td>)}
                  </tr>
                ))}</tbody>
              </table>
            )}
          </section>
        )
      })}
      <p className="mt-4"><small>G1 is each player’s oldest appearance in the window. The two games may be from different dates.</small></p>
    </Dialog>
  )
}
