import { useSearchParams } from "react-router-dom"
import { getStandings } from "@/api/standings"
import { Picker, SectionHead, Segments } from "@/components/paper/controls"
import Poster from "@/components/paper/Poster"
import { Bones, Message, Notice } from "@/components/paper/States"
import ConferenceTable from "@/components/standings/ConferenceTable"
import TeamRatings from "@/components/standings/TeamRatings"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useRequest } from "@/hooks/useRequest"
import { chicagoDate, formatDay } from "@/lib/format"
import { seasonLabel, seasonOf } from "@/lib/season"
import { conferenceOf, hasLastSeven, raceStory, rulesFor, type Conference, type Order, type RaceStory } from "@/lib/standings"

const LEAGUE_SIZE = 30
/** The table refreshes every morning, so a day and a half means a refresh was missed. */
const OLD = 36 * 36e5

export default function StandingsPage() {
  usePageTitle("Standings")
  const [params, setParams] = useSearchParams()
  const asked = params.get("conf")?.toLowerCase()
  const conference: Conference | null = asked === "east" ? "East" : asked === "west" ? "West" : null
  const sort = params.get("sort")
  const order: Order = sort === "wins" || sort === "recent" ? sort : "pct"

  function choose(key: "conf" | "sort", value: string, standard: string) {
    const next = new URLSearchParams(params)
    if (value === standard) next.delete(key)
    else next.set(key, value)
    setParams(next, { replace: true, preventScrollReset: true })
  }

  const request = useRequest("standings", getStandings)
  const all = request.data ?? []
  const shown: Conference[] = conference ? [conference] : ["East", "West"]
  const groups = shown.map(name => ({ name, rows: all.filter(row => conferenceOf(row) === name) }))
  const rows = groups.flatMap(group => group.rows)
  const season = seasonOf()
  const rules = rulesFor(season)
  const seven = hasLastSeven(all)
  const story = raceStory(all, conference)
  const { through, updatedAt } = all[0] ?? {}
  const old = updatedAt !== undefined && Date.now() - Date.parse(updatedAt) > OLD

  return (
    <>
      <SectionHead title="Standings" level={1}>
        <Segments label="Conference" value={conference?.toLowerCase() ?? "both"} onChange={value => choose("conf", value, "both")} options={[{ value: "both", label: "Both" }, { value: "east", label: "East" }, { value: "west", label: "West" }]} />
      </SectionHead>

      {request.state === "loading" ? <><Bones rows={1} height={290} label="Loading the race" /><div className="mt-6"><Bones rows={15} height={34} label="Loading standings" /></div></>
        : !request.data ? <Message title="Standings didn’t load" onRetry={request.retry} busy={request.refreshing} />
        : !all.length ? <Message title="No standings yet">The {seasonLabel(season)} table appears once the season’s first results are in.</Message>
        : (
          <>
            {request.state === "error" ? <Notice onRetry={request.retry} busy={request.refreshing}>The latest refresh failed. These standings may be out of date.</Notice>
              : old && <Notice>These standings were last refreshed on {formatDay(chicagoDate(new Date(updatedAt!)), { month: "long", day: "numeric" })}. Later results are not counted.</Notice>}
            {all.length < LEAGUE_SIZE && <Notice>{all.length} of {LEAGUE_SIZE} teams arrived. Missing teams are left out, and the seeds shown are official.</Notice>}
            {story && <Race story={story} season={season} through={through} />}

            <div className={story ? "stand-tools ruled" : "stand-tools"}>
              <p>
                {rules && <><span>Seeds 1–{rules.direct} reach the playoffs</span>{rules.playIn && <span>{rules.direct + 1}–{rules.playIn} enter the play-in</span>}</>}
                {seven && <span className="marks"><span className="form" aria-hidden="true"><i className="W" /></span> Win <span className="form" aria-hidden="true"><i className="L" /></span> Loss, latest on the right</span>}
              </p>
              <Picker label="Sort by" value={order} onChange={value => choose("sort", value, "pct")} options={[{ value: "pct", label: "Win percentage" }, { value: "wins", label: "Wins" }, { value: "recent", label: seven ? "Last 7 wins" : "Last 10 wins" }]} />
            </div>
            <div className={conference ? "tables single" : "tables"}>
              {groups.map(group => <ConferenceTable key={group.name} conference={group.name} rows={group.rows} order={order} rules={rules} seven={seven} />)}
            </div>
            <p className="mt-3"><small>
              Seeds are the official conference order, whichever way the table is sorted.
              {!through && " The feed does not say which day these standings run through."}
            </small></p>
            <TeamRatings rows={rows} />
          </>
        )}
    </>
  )
}

function Race({ story, season, through }: { story: RaceStory; season: number; through?: string }) {
  const [subject, verb] = story.headline
  return (
    <section className="feature race" aria-labelledby="race-title">
      <div className="feature-copy">
        <p className="kicker">The race / {seasonLabel(season)}{through && <> / Through {formatDay(through, { month: "short", day: "numeric" })}</>}</p>
        <h2 id="race-title">{subject} <em>{verb}</em></h2>
        <p className="copy">{story.copy}</p>
      </div>
      <Poster teamId={story.team?.id ?? null} value={story.record} label={story.record.startsWith(".") ? "Win percentage" : "Record"} caption={story.caption} />
    </section>
  )
}
