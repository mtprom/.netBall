import { Fragment, useState } from "react"
import { SortHead, type Sort } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import GameLink from "@/components/results/GameLink"
import TeamMark from "@/components/paper/TeamMark"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { formatPlayerHistoryDate, playerScore } from "@/data/player-history"
import { TEAM_INFO } from "@/data/teams"
import { percent, plural, signed } from "@/lib/format"
import type { PlayerHistoryGame } from "@/types/player-history"

type Column = "date" | "minutes" | "points" | "rebounds" | "assists" | "blocks" | "plusMinus"
const COLUMNS: { key: Exclude<Column, "date">; label: string; title: string }[] = [
  { key: "minutes", label: "MIN", title: "Minutes" },
  { key: "points", label: "PTS", title: "Points" },
  { key: "rebounds", label: "REB", title: "Rebounds" },
  { key: "assists", label: "AST", title: "Assists" },
  { key: "blocks", label: "BLK", title: "Blocks" },
  { key: "plusMinus", label: "+/−", title: "Plus-minus" },
]
const PAGE = 25

const rate = (value: number | null) => (value === null ? "–" : percent(value))
const rating = (value: number | null) => (value === null ? "–" : value.toFixed(1))
const made = (hits: number, tries: number, share: number) => (tries ? `${hits}–${tries} (${percent(share)})` : "0–0")

export default function PlayerGameLogPanel({ games }: { games: PlayerHistoryGame[] }) {
  const [sort, setSort] = useState<Sort<Column>>({ key: "date", down: true })
  const [shown, setShown] = useState(PAGE)
  const [open, setOpen] = useState<string[]>([])
  const sorted = [...games].sort((a, b) => {
    const order = sort.key === "date" ? a.date.localeCompare(b.date) : a[sort.key] - b[sort.key] || a.date.localeCompare(b.date)
    return sort.down ? -order : order
  })
  const toggle = (id: string) => setOpen(ids => (ids.includes(id) ? ids.filter(other => other !== id) : [...ids, id]))

  return (
    <Card id="game-log" tabIndex={-1}>
      <CardHeader>
        <CardTitle>Game log</CardTitle>
        <small>{plural(games.length, "game")} in the range. Select a column to sort, or a row’s arrow for the full line.</small>
      </CardHeader>
      <CardContent>
        <div className="scroll-x" role="region" aria-label="Game log" tabIndex={0}>
          <table className="ledger">
            <thead><tr>
              <SortHead name="date" label="Date" sort={sort} onSort={setSort} />
              <th scope="col" className="left">Opponent</th>
              <th scope="col">Result</th>
              {COLUMNS.map(({ key, label, title }) => <SortHead key={key} name={key} label={label} title={title} sort={sort} onSort={setSort} />)}
              <th scope="col"><span className="sr-only">Full line</span></th>
            </tr></thead>
            <tbody>{sorted.slice(0, shown).map(game => {
              const expanded = open.includes(game.gameId)
              return (
                <Fragment key={game.gameId}>
                  <tr>
                    <th scope="row" className="date">{formatPlayerHistoryDate(game.date)}</th>
                    <td className="left nowrap"><span className="club"><TeamMark id={game.opponentTeamId} size={20} />{game.isHome ? "" : "@ "}{TEAM_INFO[game.opponentTeamId]?.abbreviation ?? "NBA"}</span></td>
                    <td className="nowrap"><GameLink game={{ id: game.gameId, visitorTeamId: game.awayTeamId, homeTeamId: game.homeTeamId }}>{playerScore(game)}</GameLink></td>
                    {COLUMNS.map(({ key }) => <td key={key} className={sort.key === key ? "strong" : undefined}>{key === "minutes" ? game.minutes.toFixed(1) : key === "plusMinus" ? signed(game.plusMinus, 0) : game[key]}</td>)}
                    <td>
                      <button type="button" className="expander" aria-expanded={expanded} aria-label={`Full line, ${formatPlayerHistoryDate(game.date)}`} onClick={() => toggle(game.gameId)}><Icon name="down" /></button>
                    </td>
                  </tr>
                  {expanded && (
                    <tr><td colSpan={COLUMNS.length + 4} className="!p-0">
                      <div className="detail-grid">
                        <dl>
                          <dt>Field goals</dt><dd>{made(game.fieldGoalsMade, game.fieldGoalsAttempted, game.fieldGoalPct)}</dd>
                          <dt>Three-pointers</dt><dd>{made(game.threePointersMade, game.threePointersAttempted, game.threePointPct)}</dd>
                          <dt>Free throws</dt><dd>{made(game.freeThrowsMade, game.freeThrowsAttempted, game.freeThrowPct)}</dd>
                          <dt>True shooting</dt><dd>{rate(game.tsPct)}</dd>
                          <dt>Effective FG</dt><dd>{rate(game.efgPct)}</dd>
                        </dl>
                        <dl>
                          <dt>Steals</dt><dd>{game.steals}</dd>
                          <dt>Turnovers</dt><dd>{game.turnovers}</dd>
                          <dt>Fouls</dt><dd>{game.personalFouls}</dd>
                          <dt>Offensive, defensive rebounds</dt><dd>{game.offensiveRebounds}, {game.defensiveRebounds}</dd>
                          <dt>Role</dt><dd>{game.startPosition ? `Started at ${game.startPosition}` : "Off the bench"}</dd>
                        </dl>
                        <dl>
                          <dt>Offensive rating</dt><dd>{rating(game.offRating)}</dd>
                          <dt>Defensive rating</dt><dd>{rating(game.defRating)}</dd>
                          <dt>Net rating</dt><dd>{rating(game.netRating)}</dd>
                          <dt>Usage</dt><dd>{rate(game.usgPct)}</dd>
                          <dt>Assist, rebound rate</dt><dd>{rate(game.astPct)}, {rate(game.rebPct)}</dd>
                          <dt>PIE</dt><dd>{rate(game.pie)}</dd>
                        </dl>
                      </div>
                    </td></tr>
                  )}
                </Fragment>
              )
            })}</tbody>
          </table>
        </div>
        {shown < games.length && (
          <p className="mt-4 flex flex-wrap items-center gap-x-5 gap-y-2">
            <button type="button" className="secondary" onClick={() => setShown(shown + PAGE)}>Show {Math.min(PAGE, games.length - shown)} more</button>
            <button type="button" className="link" onClick={() => setShown(games.length)}>Show all {games.length}</button>
          </p>
        )}
      </CardContent>
    </Card>
  )
}
