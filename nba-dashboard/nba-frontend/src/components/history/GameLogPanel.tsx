import { useState } from "react"
import { SectionHead, Segments, SortHead, type Sort } from "@/components/paper/controls"
import TeamMark from "@/components/paper/TeamMark"
import GameLink from "@/components/results/GameLink"
import { formatDay, prose } from "@/lib/format"
import { identityIn } from "@/lib/franchise"
import type { HistoryGame } from "@/types/history"

type Kind = "closest" | "blowouts"
type Field = "date" | "margin"
const FIRST: Record<Kind, Sort<Field>> = { closest: { key: "margin", down: false }, blowouts: { key: "margin", down: true } }

export const marginOf = (game: HistoryGame) => Math.abs(game.homeScore - game.awayScore)
export const abbrIn = (id: number, season: number) => identityIn(id, season)?.abbreviation ?? "???"

/** Visitors first, as in every other score on the site. */
export function ArchiveScore({ game }: { game: HistoryGame }) {
  const homeWon = game.homeScore > game.awayScore
  return (
    <GameLink game={{ id: game.id, visitorTeamId: game.awayTeamId, homeTeamId: game.homeTeamId }}>
      <span className={homeWon ? "muted" : undefined}>{game.awayScore}</span>{prose("–")}<span className={homeWon ? undefined : "muted"}>{game.homeScore}</span>
    </GameLink>
  )
}

function Side({ id, season }: { id: number; season: number }) {
  return <span className="club"><TeamMark id={id} size={20} /><abbr title={identityIn(id, season)?.fullName}>{abbrIn(id, season)}</abbr></span>
}

export default function GameLogPanel({ closest, blowouts, teamId }: { closest: HistoryGame[]; blowouts: HistoryGame[]; teamId: number | null }) {
  const [kind, setKind] = useState<Kind>("closest")
  const [sort, setSort] = useState(FIRST.closest)
  const games = [...(kind === "closest" ? closest : blowouts)].sort((a, b) =>
    ((sort.key === "margin" ? marginOf(a) - marginOf(b) : 0) || a.date.localeCompare(b.date) * (sort.key === "margin" && !sort.down ? -1 : 1)) * (sort.down ? -1 : 1))
  const won = (game: HistoryGame) => (game.homeTeamId === teamId) === (game.homeScore > game.awayScore)

  return (
    <section>
      <SectionHead title={kind === "closest" ? "Closest games" : "Biggest margins"}>
        <Segments label="Games shown" value={kind} onChange={next => { setKind(next); setSort(FIRST[next]) }} options={[{ value: "closest", label: "Closest" }, { value: "blowouts", label: "Blowouts" }]} />
      </SectionHead>
      {games.length === 0 ? <p className="copy muted">{kind === "blowouts" ? "No game in this range was decided by 20 or more." : "No games in this range."}</p> : (
        <div className="scroll-x tall" tabIndex={0} role="region" aria-label={kind === "closest" ? "Closest games" : "Games decided by 20 or more"}>
          <table className="ledger archive-games">
            <thead className="sticky-head"><tr>
              <SortHead name="date" label="Date" sort={sort} onSort={setSort} />
              <th scope="col" className="left">Away</th><th scope="col">Score</th><th scope="col" className="left">Home</th>
              <SortHead name="margin" label="Margin" sort={sort} onSort={setSort} />
            </tr></thead>
            <tbody>{games.map(game => (
              <tr key={game.id}>
                <th scope="row" className="date">{formatDay(game.date)}</th>
                <td className="left"><Side id={game.awayTeamId} season={game.seasonYear} /></td>
                <td className="nowrap"><b><ArchiveScore game={game} /></b></td>
                <td className="left"><Side id={game.homeTeamId} season={game.seasonYear} /></td>
                <td className="nowrap">{teamId === null ? marginOf(game) : <span className={won(game) ? "win" : "loss"}>{won(game) ? "Won" : "Lost"} by {marginOf(game)}</span>}</td>
              </tr>
            ))}</tbody>
          </table>
        </div>
      )}
      <p className="mt-3"><small>Up to 20 games. Blowouts were decided by 20 points or more.</small></p>
    </section>
  )
}
