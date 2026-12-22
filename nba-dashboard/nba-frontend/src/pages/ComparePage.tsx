import { useRef, useState } from "react"
import { useSearchParams } from "react-router-dom"
import { getPlayerHistory } from "@/api/player-history"
import GameLogs from "@/components/compare/GameLogs"
import Measures from "@/components/compare/Measures"
import PlayerDialog from "@/components/compare/PlayerDialog"
import Side from "@/components/compare/Side"
import { PageHead, SectionHead, Segments } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import Plot from "@/components/paper/Plot"
import { Notice } from "@/components/paper/States"
import { CHART } from "@/data/palette"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useRememberPlayer } from "@/hooks/useRememberPlayer"
import { useRequest } from "@/hooks/useRequest"
import { latestAppearances, opponentOf, parseStat, perGame, RECENT_STATS, type RecentStat } from "@/lib/appearances"
import { difference, sampleText, settle, shortNames, type Pair } from "@/lib/compare"
import { formatDay } from "@/lib/format"
import { parsePlayer, playerKey } from "@/lib/links"
import type { PlayerRef } from "@/lib/recent-players"
import { FIRST_SEASON, seasonOf } from "@/lib/season"
import type { PlayerHistoryGame, PlayerHistoryResponse } from "@/types/player-history"

const SIDES = ["a", "b"] as const

export default function ComparePage() {
  const [params, setParams] = useSearchParams()
  const [picking, setPicking] = useState<0 | 1 | null>(null)
  const [log, setLog] = useState<{ only: number | null } | null>(null)
  const size = params.get("last") === "10" ? 10 : 5
  const stat = parseStat(params.get("stat"))

  const a = parsePlayer(params.get("a"))
  const b = parsePlayer(params.get("b"))
  // The same player twice is not a comparison. The second side goes back to being empty.
  const ids: Pair<number | null> = [a, b === a ? null : b]
  const requests = usePlayers(ids)
  const games = requests.map(request => latestAppearances(request?.data?.gameLog ?? [], size).reverse()) as Pair<PlayerHistoryGame[]>
  const [left, right] = requests.map(request => request?.data?.player)
  const names = left && right ? shortNames([left.playerName, right.playerName]) : null
  useRememberPlayer(right)
  useRememberPlayer(left)
  usePageTitle(names ? `${names[0]} and ${names[1]}` : "Compare players")

  function put(changes: Record<string, string | null>, replace = true) {
    const query = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value === null) query.delete(key)
      else query.set(key, value)
    }
    setParams(query, { replace, preventScrollReset: true })
  }
  function pick(player: PlayerRef) {
    put({ [SIDES[picking!]]: playerKey(player.id, player.name) }, false)
    setPicking(null)
  }
  const other = picking === null ? null : [right, left][picking]
  const otherId = picking === null ? null : ids[1 - picking]
  const stale = requests.find(request => request?.state === "error" && request.data)

  return (
    <>
      <PageHead kicker="Compare players" title={<>Head to <em>head.</em></>}>
        <Segments label="Recent appearances" value={size} onChange={next => put({ last: next === 10 ? "10" : null })} options={[{ value: 5, label: "Last 5" }, { value: 10, label: "Last 10" }]} />
      </PageHead>
      {stale && <Notice onRetry={stale.retry} busy={stale.refreshing}>The latest refresh failed. These numbers may be out of date.</Notice>}

      <div className="compare">
        <Side request={requests[0]} games={games[0]} onChange={() => setPicking(0)} />
        {names
          ? <Measures names={names} games={games} onSwap={() => put({ a: params.get("b"), b: params.get("a") })} />
          : <div className="measures waiting"><p className="copy">{ids.includes(null) ? "Choose two players to set their recent games side by side." : "Both players need to load before their numbers can be compared."}</p></div>}
        <Side request={requests[1]} games={games[1]} onChange={() => setPicking(1)} />
      </div>

      {names && <GameByGame names={names} games={games} size={size} stat={stat} onStat={next => put({ stat: next === "points" ? null : next })} onOpen={only => setLog({ only })} />}

      {picking !== null && <PlayerDialog current={ids[picking]} other={otherId === null ? null : { id: otherId, name: other?.playerName ?? "That player" }} onPick={pick} onClose={() => setPicking(null)} />}
      {log && left && right && <GameLogs sides={[left, right].map((player, i) => ({ name: player.playerName, games: games[i] }))} only={log.only} stat={stat} onClose={() => setLog(null)} />}
    </>
  )
}

/** Loads both players, in the order they are shown. */
function usePlayers(ids: Pair<number | null>) {
  const slots = useRef<Pair<number | null>>([null, null])
  slots.current = settle(slots.current, ids)
  const [one, two] = slots.current
  const latest = seasonOf()
  const load = (id: number | null) => getPlayerHistory(id!, FIRST_SEASON, latest)
  const first = useRequest<PlayerHistoryResponse>(one === null ? null : `player-${one}`, () => load(one))
  const second = useRequest<PlayerHistoryResponse>(two === null ? null : `player-${two}`, () => load(two))
  return ids.map(id => (id === null ? null : id === one ? first : second)) as Pair<typeof first | null>
}

type GameByGameProps = {
  names: Pair<string>
  games: Pair<PlayerHistoryGame[]>
  size: number
  stat: RecentStat
  onStat: (stat: RecentStat) => void
  onOpen: (only: number | null) => void
}

function GameByGame({ names, games, size, stat, onStat, onOpen }: GameByGameProps) {
  const { title } = RECENT_STATS.find(entry => entry.value === stat)!
  const count = Math.max(games[0].length, games[1].length)
  const order = Array.from({ length: count }, (_, i) => i)
  const averages = games.map(list => perGame(list, stat))
  const high = Math.max(1, ...games.flat().map(game => game[stat]))
  const short = names.filter((_, i) => games[i].length < size)

  return (
    <>
      <SectionHead title="Game by game">
        <Segments label="Statistic" value={stat} onChange={onStat} options={RECENT_STATS.map(({ value, label, title }) => ({ value, label, title }))} />
      </SectionHead>
      <div className="split">
        <div>
          <Plot
            title={`${title} by appearance, ${names[0]} and ${names[1]}`}
            kind="line"
            height={250}
            domain={[0, high]}
            labelHeading="Game"
            labels={order.map(i => `G${i + 1}`)}
            details={order.map(i => `Game ${i + 1}`)}
            series={names.map((name, side) => ({
              name,
              color: side ? CHART.ink : CHART.rust,
              dash: side === 1,
              values: order.map(i => games[side][i]?.[stat] ?? null),
              captions: order.map(i => games[side][i] && `${formatDay(games[side][i].date)}, ${opponentOf(games[side][i])}`),
            }))}
            onSelect={onOpen}
            selectLabel="Open game"
          />
          <p><small>
            {count > 0 && "Matched by order of appearance, oldest first, so dates can differ. Select a game to inspect the numbers."}
            {short.length > 0 && ` ${short.join(" and ")} ${short.length > 1 ? "have" : "has"} fewer than ${size} appearances on record.`}
          </small></p>
        </div>
        <section className="gap" aria-live="polite">
          <h3 className="kicker">The difference</h3>
          <Gap names={names} averages={averages} counts={[games[0].length, games[1].length]} noun={title.toLowerCase()} />
          {count > 0 && <button type="button" className="secondary" onClick={() => onOpen(null)}>View game logs <Icon name="right" /></button>}
        </section>
      </div>
    </>
  )
}

function Gap({ names, averages: [a, b], counts, noun }: { names: Pair<string>; averages: (number | null)[]; counts: Pair<number>; noun: string }) {
  if (a === null || b === null) return <p className="copy">There is nothing to compare until both players have an appearance on record.</p>
  const { amount, leader } = difference([a, b])
  const sample = sampleText(counts, names)
  return leader === null
    ? <><p className="big level">Even at {a.toFixed(1)}</p><p className="copy">Both players averaged {a.toFixed(1)} {noun} per game {sample}.</p></>
    : <><p className="big">{amount}</p><p className="copy">{names[leader]} averaged <strong>{amount} more {noun}</strong> per game {sample}.</p></>
}
