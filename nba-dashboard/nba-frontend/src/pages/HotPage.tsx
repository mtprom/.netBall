import { Link, useSearchParams } from "react-router-dom"
import { loadScoring } from "@/api/hot"
import { getStandings } from "@/api/standings"
import FormTable, { type FormView } from "@/components/hot/FormTable"
import ScoringJumps from "@/components/hot/ScoringJumps"
import WinningStreaks from "@/components/hot/WinningStreaks"
import { SectionHead, Segments } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import Poster from "@/components/paper/Poster"
import { Bones, Message, Notice } from "@/components/paper/States"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useRequest } from "@/hooks/useRequest"
import { surname, topJumps, winningRuns } from "@/lib/form"
import { formatDay, plural, signed } from "@/lib/format"
import { playerPath } from "@/lib/links"
import { longName } from "@/lib/slate"
import type { ScoringJump } from "@/types"

export default function HotPage() {
  usePageTitle("Hot")
  const [params, setParams] = useSearchParams()
  const window = params.get("window") === "10" ? 10 : 5
  const view: FormView = {
    of: params.get("form") === "teams" ? "teams" : "players",
    trend: params.get("trend") === "cold" ? "cold" : "hot",
    against: params.get("against") === "last-season" ? "last-season" : "earlier",
  }

  /** Keeps the choice in the address. Defaults are left out so links stay short. */
  function choose(change: Partial<FormView> & { window?: number }) {
    const next = new URLSearchParams(params)
    const { window: size = window, of, trend, against } = { ...view, ...change }
    const write = (key: string, value: string, standard: string) => value === standard ? next.delete(key) : next.set(key, value)
    write("window", String(size), "5")
    write("form", of, "players")
    write("trend", trend, "hot")
    write("against", against, "earlier")
    setParams(next, { replace: true, preventScrollReset: true })
  }

  const scoring = useRequest(`scoring-${window}`, () => loadScoring(window))
  const standings = useRequest("standings", getStandings)
  const board = scoring.data
  const jumps = topJumps(board?.players ?? [])
  const { runs, more } = winningRuns(standings.data ?? [])

  return (
    <>
      <SectionHead title="Hot" level={1}>
        <Segments label="Recent appearances" value={window} onChange={size => choose({ window: size })} options={[{ value: 5, label: "Last 5" }, { value: 10, label: "Last 10" }]} />
      </SectionHead>
      {scoring.state === "error" && board && <Notice onRetry={scoring.retry} busy={scoring.refreshing}>The latest refresh failed. These numbers may be out of date.</Notice>}

      {scoring.state === "loading" ? <Bones rows={1} height={338} label="Loading the top scoring jump" />
        : !board ? <Message title="Scoring jumps didn’t load" onRetry={scoring.retry} busy={scoring.refreshing}>The rest of the page still works.</Message>
        : !jumps.length ? <Message title="No scoring jumps yet">A player needs {window} recent appearances and at least {window} earlier ones this season.</Message>
        : <TopJump player={jumps[0]} window={window} />}

      <div className="split analysis">
        <section>
          <div className="bar"><h2 className="!text-[25px]">Scoring jumps</h2><small>Points per game</small></div>
          {scoring.state === "loading" ? <Bones rows={5} height={46} label="Loading scoring jumps" />
            : jumps.length > 0 ? (
              <>
                <ScoringJumps players={jumps} window={window} />
                <p className="mt-2"><small>
                  {board!.eligible !== null
                    ? <>Ranked across {plural(board!.eligible, "player")} with at least {window} earlier appearances{board!.through && `, through ${formatDay(board!.through, { month: "long", day: "numeric" })}`}.</>
                    : <>Drawn from the players with the strongest and weakest overall form, so some large jumps may be missing.</>}
                  {" "}Changes are worked out before rounding.
                </small></p>
              </>
            ) : <p className="copy muted">{board ? "Nothing to list yet." : "The list didn’t load."}</p>}
        </section>
        <section>
          <div className="bar"><h2 className="!text-[25px]">Winning streaks</h2><Link className="link" to="/standings">Standings <Icon name="right" /></Link></div>
          {standings.state === "error" && standings.data && <Notice onRetry={standings.retry} busy={standings.refreshing}>The latest refresh failed. These streaks may be out of date.</Notice>}
          {standings.state === "loading" ? <Bones rows={5} height={46} label="Loading winning streaks" />
            : !standings.data ? <Message title="Streaks didn’t load" onRetry={standings.retry} busy={standings.refreshing} />
            : runs.length ? <WinningStreaks runs={runs} more={more} />
            : <p className="copy muted">No team has won two in a row.</p>}
        </section>
      </div>

      <FormTable window={window} view={view} onView={choose} />
    </>
  )
}

function TopJump({ player, window }: { player: ScoringJump; window: number }) {
  const { playerName, team, ptsAvg, baselinePtsAvg, ptsDelta, baselineGamesPlayed } = player
  const change = Math.abs(ptsDelta).toFixed(1)
  return (
    <section className="feature surge" aria-labelledby="surge-title">
      <div className="feature-copy">
        <p className="kicker">Scoring surge / {longName(team)}</p>
        <h2 id="surge-title">{surname(playerName)} is up <em>{change} points a game.</em></h2>
        <p className="copy">{playerName} averaged {ptsAvg.toFixed(1)} points over the last {window} appearances, up from {baselinePtsAvg.toFixed(1)} {baselineGamesPlayed ? `in ${baselineGamesPlayed} earlier ones this season` : "earlier this season"}.</p>
        <Link className="primary" to={playerPath(player.playerId, playerName)}>Player history <Icon name="right" /></Link>
      </div>
      <Poster teamId={team.id} value={signed(ptsDelta)} label="Points per game" caption={longName(team)} />
    </section>
  )
}
