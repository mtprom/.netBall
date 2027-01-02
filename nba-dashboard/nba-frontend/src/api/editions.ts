import { readPublished } from "./daily"
import { TEAM_INFO } from "../data/teams"
import type { Paper, Story } from "../types/daily"

/** Made-up teams have no page, color or label, so a sample prints its own score line instead. */
function withoutUnknownTeams(paper: Paper): Paper {
  const known = (id: number | null) => id !== null && id in TEAM_INFO
  const plain = (story: Story): Story => ({
    ...story,
    teamId: known(story.teamId) ? story.teamId : null,
    playerId: known(story.teamId) ? story.playerId : null,
    game: story.game && known(story.game.homeTeamId) && known(story.game.visitorTeamId) ? story.game : null,
  })
  return { ...paper, teamStories: null, readingRoom: paper.readingRoom?.map(plain), stories: paper.stories.map(plain), onThisDay: paper.onThisDay && plain(paper.onThisDay) }
}

/** The demo takes only files marked fictional. Every other page takes only real editions for the day. */
export function readEdition(data: unknown, demo: boolean, date: string): Paper {
  if (!demo) return readPublished(data, SOURCE, date)
  // `desk demo` wraps the published file with the private draft it came from.
  const wrapped = data as { paper?: unknown } | null
  return withoutUnknownTeams(readPublished(wrapped?.paper ?? data, "fictional"))
}

// Only the offline sample site may show made-up editions as the daily paper.
const SOURCE = import.meta.env.VITE_FIXTURES ? "fictional" : "nba"

/** Loads one edition. Null means none exists for the date; an unreadable or rejected edition throws. */
export async function loadEdition(date: string, demo: boolean): Promise<Paper | null> {
  const response = await fetch(demo ? "/desk-demo.json" : `/editions/${date}.json`, { cache: "no-store" })
  // A static host answers a missing file with 404 or with the application page.
  if (response.status === 404 || response.headers.get("content-type")?.includes("text/html")) return null
  if (!response.ok) throw new Error(`Edition request failed with ${response.status}`)
  return readEdition(await response.json(), demo, date)
}
