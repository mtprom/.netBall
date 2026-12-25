import { readDaily, readPublished, type Edition } from "./daily"
import { getEdition, PROPOSED } from "./pending"
import { TEAM_INFO } from "../data/teams"
import type { Paper } from "../types/daily"

/** Presents a version 1 example, which carries one bare headline, through the same page. */
export function toPaper({ edition, gameDate, lead, reason, results }: Edition): Paper {
  return {
    edition, gameDate, reconstructed: true, note: null,
    status: lead === null ? "limited" : "complete",
    reason: reason ?? null,
    finals: results ?? [],
    stories: lead === null ? [] : [{
      id: `${edition}-lead`, place: "", headline: lead.headline, deck: "", body: [], game: null,
      resultText: lead.result, gameId: lead.gameId, teamId: null, playerId: null, playerName: null,
      figure: lead.points === null ? null : { value: String(lead.points), label: "Points" },
      split: lead.points === null || lead.teammates === null ? null
        : [{ label: "Featured player", value: lead.points }, { label: "Teammates", value: lead.teammates }],
      evidence: null, related: [], sources: [],
    }],
  }
}

/** Made-up teams have no page, color or label, so a sample prints its own score line instead. */
function withoutUnknownTeams(paper: Paper): Paper {
  const known = (id: number | null) => id !== null && id in TEAM_INFO
  return { ...paper, stories: paper.stories.map(story => ({
    ...story,
    teamId: known(story.teamId) ? story.teamId : null,
    playerId: known(story.teamId) ? story.playerId : null,
    game: story.game && known(story.game.homeTeamId) && known(story.game.visitorTeamId) ? story.game : null,
  })) }
}

/** The demo takes only files marked fictional. Every other page takes only real editions for the day. */
export function readEdition(data: unknown, demo: boolean, date: string): Paper {
  if (!demo) return readPublished(data, "nba", date)
  const sample = data as { schemaVersion?: number; paper?: unknown } | null
  // `desk demo` wraps the published file with the private draft it came from.
  if (sample?.paper) return withoutUnknownTeams(readPublished(sample.paper, "fictional"))
  return sample?.schemaVersion === 1 ? toPaper(readDaily(data, demo)) : withoutUnknownTeams(readPublished(data, "fictional"))
}

/** Loads one edition. Null means none exists for the date; an unreadable or rejected edition throws. */
export async function loadEdition(date: string, demo: boolean, revision: number | null = null): Promise<Paper | null> {
  if (PROPOSED && !demo) return getEdition(date, revision)
  if (revision !== null) return null // Published files keep one version.
  const response = await fetch(demo ? "/desk-demo.json" : `/editions/${date}.json`, { cache: "no-store" })
  // A static host answers a missing file with 404 or with the application page.
  if (response.status === 404 || response.headers.get("content-type")?.includes("text/html")) return null
  if (!response.ok) throw new Error(`Edition request failed with ${response.status}`)
  return readEdition(await response.json(), demo, date)
}
