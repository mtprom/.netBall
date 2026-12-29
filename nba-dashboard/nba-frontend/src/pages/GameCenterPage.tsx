import { useEffect, useState } from "react"
import { Link, useParams } from "react-router-dom"
import { loadEdition } from "@/api/editions"
import { loadGame } from "@/api/game-center"
import { getMatchupHistory, getTeamAverages } from "@/api/games"
import StandingsNotice from "../components/standings/StandingsNotice"
import { getStandings } from "@/api/standings"
import Averages from "@/components/game-center/Averages"
import BoxScore from "@/components/game-center/BoxScore"
import LineScore from "@/components/game-center/LineScore"
import Scoreboard from "@/components/game-center/Scoreboard"
import MatchPoster from "@/components/games/MatchPoster"
import PreviousMeetings from "@/components/games/PreviousMeetings"
import { PageHead, SectionHead } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import PhotoCredit from "@/components/paper/PhotoCredit"
import Poster from "@/components/paper/Poster"
import { Bones, Message, Notice } from "@/components/paper/States"
import { overtime } from "@/components/results/results"
import { TEAM_INFO } from "@/data/teams"
import { usePageTitle } from "@/hooks/usePageTitle"
import { usePortrait } from "@/hooks/usePortrait"
import { useRequest } from "@/hooks/useRequest"
import { chicagoDate, formatDay, prose } from "@/lib/format"
import { boxState, clockText, leaderText, periodsOf, scoreHeadline, stageOf, swingText, topScorers, type Stage } from "@/lib/game"
import { parseGame, playerKey, teamPath } from "@/lib/links"
import { centralTime, daysOff, easternToday, previewFacts } from "@/lib/slate"
import type { MatchupHistory, Team } from "@/types"
import type { GameDetail } from "@/types/game"

const POLL = 30_000
const LONG_DAY = { weekday: "long", month: "long", day: "numeric", year: "numeric" } as const
const SHORT_DAY = { month: "short", day: "numeric" } as const
const NO_TEAM = { name: "Team", fullName: "Team", abbreviation: "NBA", city: "", conference: "", division: "" }
const nick = (id: number) => TEAM_INFO[id]?.name ?? "Team"

export default function GameCenterPage() {
  const { game: slug } = useParams()
  const address = parseGame(slug)
  const [poll, setPoll] = useState(false)
  const { data, state, retry, refreshing } = useRequest(address && `game-${slug}`, () => loadGame(address!), poll ? POLL : undefined)
  const stage = data && stageOf(data)
  usePageTitle(data ? `${nick(data.visitorTeamId)} at ${nick(data.homeTeamId)}` : "Game Center")

  // Only fixtures serve live detail. Never poll the production slate fallback.
  const moving = import.meta.env.VITE_FIXTURES === "1" && (stage === "live" || stage === "delayed" || stage === "late")
  useEffect(() => setPoll(moving), [moving])

  if (address && state === "loading") return <div className="pt-10"><Bones rows={1} height={150} label="Loading the game" /><div className="mt-6"><Bones rows={1} height={330} label="Loading the details" /></div></div>
  if (address && !data && state !== "ready") return <div className="pt-10"><Message level={1} title="This game didn’t load" onRetry={retry} busy={refreshing}>The rest of the site still works.</Message></div>
  if (!data || !stage) {
    const teams = address ? [address.visitorTeamId, address.homeTeamId].filter((id): id is number => id !== null) : []
    return (
      <div className="pt-10">
        <Message level={1} title="No page for this game" action={<p className="flex flex-wrap justify-center gap-2.5"><Link className="primary" to="/games">Games <Icon name="right" /></Link>{teams.map(id => <Link key={id} className="secondary" to={teamPath(id)}>{nick(id)} history</Link>)}</p>}>
          The link may be wrong, or the game may not be in the archive.
        </Message>
      </div>
    )
  }
  return <Center key={data.id} game={data} stage={stage} failed={state === "error"} retry={retry} refreshing={refreshing} />
}

type Props = { game: GameDetail; stage: Stage; failed: boolean; retry: () => void; refreshing: boolean }

function Center({ game, stage, failed, retry, refreshing }: Props) {
  const { visitorTeamId, homeTeamId, visitorScore, homeScore } = game
  const ids: [number, number] = [visitorTeamId, homeTeamId]
  const ahead = !["live", "delayed", "final"].includes(stage), over = stage === "final"
  const standings = useRequest(ahead ? "standings" : null, getStandings)
  const averages = useRequest(ahead ? `averages-${ids.join()}` : null, () => getTeamAverages(ids))
  const matchup = useRequest(`matchup-${ids.join()}`, () => getMatchupHistory(homeTeamId, visitorTeamId))
  const paperDay = new Date(Date.parse(game.gameDate) + (over ? 864e5 : 0)).toISOString().slice(0, 10)
  const edition = useRequest(paperDay <= chicagoDate() ? `edition-${paperDay}` : null, () => loadEdition(paperDay, false))

  const found = periodsOf(game)
  const periods = found === "mismatch" ? null : found
  const join = game.neutralSite ? "vs." : "at"
  const team = (id: number): Team => ({ id, ...(TEAM_INFO[id] ?? NO_TEAM) })
  const incomplete = boxState(game.visitorPlayers, visitorScore) === "partial" || boxState(game.homePlayers, homeScore) === "partial"
  const leaders = [topScorers(game.visitorPlayers, visitorScore), topScorers(game.homePlayers, homeScore)]
  const place = [game.arena, game.neutralSite === false && TEAM_INFO[homeTeamId]?.city, game.neutralSite && "Neutral site"].filter(Boolean).join(" · ")
  const stories = edition.data?.stories.filter(story => (over ? story.gameId === game.id : story.teamId !== null && ids.includes(story.teamId))) ?? []
  const day = formatDay(game.gameDate, SHORT_DAY)
  const extra = periods ? Math.max(0, periods.rows[0].length - 4) : game.overtimes ?? 0

  return (
    <>
      <PageHead kicker={`Game Center / ${formatDay(game.gameDate, LONG_DAY)}`} title={<>{nick(visitorTeamId)} {join} <em>{nick(homeTeamId)}</em></>}>
        <Link className="link" to={game.gameDate === easternToday() ? `/games?game=${game.id}` : "/games"}>Games <Icon name="right" /></Link>
      </PageHead>
      {failed && <Notice onRetry={retry} busy={refreshing}>The latest check failed. This page may be out of date.</Notice>}

      {!failed && stage === "delayed" && <Notice onRetry={retry} busy={refreshing}>Score updates are delayed.</Notice>}
      {!failed && over && incomplete &&
        <Notice onRetry={retry} busy={refreshing}>The box score is incomplete.</Notice>}
      <Scoreboard visitor={{ id: visitorTeamId, score: visitorScore, lost: over && visitorScore! < homeScore! }} home={{ id: homeTeamId, score: homeScore, lost: over && homeScore! < visitorScore! }}>
        <Status game={game} stage={stage} day={day} extra={extra} />
      </Scoreboard>

      <section className="match">
        <div className="gamecard">
          <Art game={game} leaders={leaders} place={place} team={team} over={over} />
          <div>
            <p className="kicker">{ahead ? "Preview" : over ? "Game recap" : stage === "live" ? "The game so far" : "Last score received"}</p>
            <h2>{headline()}</h2>
            <p className="copy">{prose(summary())}</p>
            <p className="game-actions">{action()}</p>
          </div>
        </div>
        <aside>
          {ahead ? <>
            <h2>Season averages</h2>
            {standings.state === "loading" || averages.state === "loading" ? <Bones rows={6} label="Loading season averages" /> : <>
              <StandingsNotice request={standings} />
              {averages.state === "error" && <Notice onRetry={averages.retry} busy={averages.refreshing}>Team averages didn’t load.</Notice>}
              <Averages ids={ids} averages={averages.data ?? []} standings={standings.data ?? []} day={game.gameDate} caption={`${nick(visitorTeamId)} and ${nick(homeTeamId)} this season`} />
            </>}
            <Link className="link mt-2" to={teamPath(homeTeamId)}>{nick(homeTeamId)} team history <Icon name="right" /></Link>
          </> : <>
            <h2>Line score</h2>
            {periods ? <LineScore game={game} periods={periods} />
              : <p className="copy muted">{found === "mismatch" ? "The quarter scores don’t add up to the total yet, so they aren’t shown." : "Scoring by quarter isn’t available for this game."}</p>}
          </>}
        </aside>
      </section>

      {stories.length > 0 && (
        <ul className="in-paper">
          {stories.map(story => <li key={story.id}><Link to={paperDay === chicagoDate() ? "/" : `/?date=${paperDay}`}><small>In the paper, {formatDay(paperDay, SHORT_DAY)}</small>{story.headline} <Icon name="right" /></Link></li>)}
        </ul>
      )}

      {!ahead && (game.homePlayers.length > 0 || game.visitorPlayers.length > 0) && <BoxScore game={game} />}

      <div className="pairs meetings-row">
        {!ahead && game.pregame && (
          <section>
            <SectionHead title="Before tipoff" />
            <Averages ids={ids} averages={game.pregame} day={game.gameDate} caption="Records and averages entering this game" />
            <p className="mt-3"><small>Records and per-game averages from earlier games that season.</small></p>
          </section>
        )}
        <section>
          <SectionHead title="Recent meetings" />
          <Meetings matchup={matchup.data} without={game.id} state={matchup.state} retry={matchup.retry} busy={matchup.refreshing} />
        </section>
      </div>
      {game.source && <p className="mt-6"><small>Source: {game.source}</small></p>}
    </>
  )

  function headline(): string {
    const scored = scoreHeadline(game, stage)
    if (scored) return scored
    if (stage === "postponed") return "This game is off"
    if (stage === "late") return "Waiting for a first score"
    if (stage === "unconfirmed") return "Status not confirmed"
    const [away, home] = ids.map(id => standings.data?.find(row => row.team.id === id))
    if (away && home) return `${away.wins}–${away.losses} meets ${home.wins}–${home.losses}`
    return stage === "tbd" ? "The time is still to be set" : `Tipoff at ${centralTime(new Date(game.tipoff!))}`
  }

  function summary(): string {
    if (!ahead) {
      const facts = [
        periods && swingText(game, periods),
        // The winner, or the team in front, comes first.
        ...(homeScore! > visitorScore! ? [1, 0] : [0, 1]).map(i => leaderText(ids[i], leaders[i], stage !== "live")),
        incomplete && "Some player lines are missing, so scoring leaders wait for the full box score.",
        stage === "delayed" && "Scores here have stopped updating, so the game may have moved on.",
      ].filter(Boolean)
      return facts.join(" ") || `This one was played on ${formatDay(game.gameDate, LONG_DAY)}. No period scores or player lines are available for it.`
    }
    const lead = {
      postponed: "No new date is listed here.",
      late: `Tipoff was set for ${game.tipoff ? centralTime(new Date(game.tipoff)) : "earlier"} CT, but no score has arrived.`,
      unconfirmed: "The schedule lists no tip time or score. The game may be about to start, postponed or waiting for a time.",
      tbd: "The schedule has no tip time yet.",
    }[stage as string]
    const facts = previewFacts([0, 1].map(i => ({
      team: team(ids[i]), row: standings.data?.find(row => row.team.id === ids[i]),
      off: daysOff(averages.data?.find(row => row.teamId === ids[i])?.lastPlayed, game.gameDate),
    })) as Parameters<typeof previewFacts>[0])
    return [lead, ...facts].filter(Boolean).join(" ") || `${place || "The arena isn’t listed."}`
  }

  function action() {
    const [away, home] = leaders.map(list => list.at(0))
    if (!ahead && away && home && away.playerId > 0 && home.playerId > 0) {
      return <Link className="primary" to={`/compare?a=${playerKey(away.playerId, away.playerName)}&b=${playerKey(home.playerId, home.playerName)}`}>Compare top scorers <Icon name="right" /></Link>
    }
    if (ahead && game.gameDate === easternToday()) return <Link className="primary" to={`/games?game=${game.id}`}>Full preview <Icon name="right" /></Link>
    return <Link className="secondary" to={teamPath(homeTeamId)}>{nick(homeTeamId)} history <Icon name="right" /></Link>
  }
}

function Status({ game, stage, day, extra }: { game: GameDetail; stage: Stage; day: string; extra: number }) {
  const tip = game.tipoff && centralTime(new Date(game.tipoff))
  const seen = game.updatedAt && centralTime(new Date(game.updatedAt)).replace(" ", "\u00a0")
  const [label, value, note] = {
    scheduled: ["Tipoff", `${tip} CT`, day],
    late: ["Tipoff", `${tip} CT`, "No score yet"],
    tbd: ["Tipoff", "To be set", day],
    unconfirmed: ["Status", "Not confirmed", day],
    postponed: ["Postponed", day, "No new date"],
    live: ["Live", clockText(game) ?? "Under way", seen && `As of ${seen}\u00a0CT`],
    // The clock is left out: by now it is wrong.
    delayed: ["Delayed", "Last score", seen ? `From ${seen}\u00a0CT` : "Time unknown"],
    final: [["Final", overtime(extra)].filter(Boolean).join(" / "), day, game.gameDate.slice(0, 4)],
  }[stage]
  return <><p className="kicker">{stage === "live" && <i className="live-dot" aria-hidden="true" />}{label}</p><b>{value}</b>{note && <small>{note}</small>}</>
}

type ArtProps = { game: GameDetail; leaders: ReturnType<typeof topScorers>[]; place: string; team: (id: number) => Team; over: boolean }

/** The night's top scorer once the box score adds up, otherwise the two teams. */
function Art({ game, leaders, place, team, over }: ArtProps) {
  const [away, home] = leaders
  const best = over && away.length && home.length ? (home[0].points > away[0].points ? home : away[0].points > home[0].points ? away : null) : null
  if (best?.length === 1) {
    const [player] = best, atHome = best === home
    const total = (atHome ? game.homeScore : game.visitorScore)!
    return <ScorerArt teamId={atHome ? game.homeTeamId : game.visitorTeamId} player={player} teammates={total - player.points} />
  }
  const entry = { game: { ...game, date: game.gameDate, homeScore: game.homeScore ?? 0, visitorScore: game.visitorScore ?? 0, neutralSite: game.neutralSite ?? undefined }, homeTeam: team(game.homeTeamId), visitorTeam: team(game.visitorTeamId) }
  return <MatchPoster entry={entry} caption={place} />
}

function ScorerArt({ teamId, player, teammates }: { teamId: number; player: ReturnType<typeof topScorers>[number]; teammates: number }) {
  const [portrait, dropPortrait] = usePortrait(player.playerId)
  return (
    <div className="scorer-art">
      <Poster teamId={teamId} value={String(player.points)} label="Points" caption={player.playerName} split={[{ label: player.playerName, value: player.points }, { label: "Teammates", value: teammates }]} portrait={portrait} onLost={dropPortrait} />
      {portrait && <PhotoCredit portrait={portrait} />}
    </div>
  )
}

function Meetings({ matchup, without, state, retry, busy }: { matchup: MatchupHistory | null; without: string; state: string; retry: () => void; busy: boolean }) {
  if (state === "loading") return <Bones rows={5} label="Loading recent meetings" />
  if (!matchup) return <Message title="Recent meetings didn’t load" onRetry={retry} busy={busy}>The rest of the page still works.</Message>
  const games = matchup.games.filter(({ game }) => game.id !== without)
  if (!games.length) return <p className="copy muted">The archive has no other finished games between these teams.</p>
  const teamWins = games.filter(({ game }) => (game.homeTeamId === matchup.team.id) === (game.homeScore > game.visitorScore)).length
  return <PreviousMeetings matchup={{ ...matchup, games, teamWins, opponentWins: games.length - teamWins }} />
}
