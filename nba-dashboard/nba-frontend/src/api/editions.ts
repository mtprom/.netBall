import { readDaily, type Edition } from "./daily"
import { getEdition, PROPOSED } from "./pending"
import type { Paper, Story } from "../types/daily"

/** Presents a published edition file through the same page as a full edition. */
export function toPaper(edition: Edition): Paper {
  const { lead } = edition
  const printed = lead === null ? [] : [lead, ...(edition.briefs ?? [])]
  const stories = printed.map((lead, i): Story => ({
    id: `${edition.edition}-${i === 0 ? "lead" : `brief-${i}`}`,
    place: "",
    headline: lead.headline,
    deck: i === 0 ? edition.tagline ?? "" : lead.result,
    body: [],
    game: null,
    resultText: lead.result,
    gameId: lead.gameId,
    teamId: null,
    playerId: null,
    playerName: null,
    figure: lead.points === null ? null : { value: String(lead.points), label: "Points" },
    split: lead.points === null || lead.teammates === null ? null : [{ label: "Featured player", value: lead.points }, { label: "Teammates", value: lead.teammates }],
    evidence: null,
    related: [],
    sources: [],
  }))
  return {
    edition: edition.edition,
    gameDate: edition.gameDate,
    status: lead === null ? "limited" : "complete",
    reason: edition.reason ?? null,
    reconstructed: edition.reconstructed ?? false,
    note: null,
    stories,
    finals: edition.results ?? [],
  }
}

/** Loads one edition. Null means none exists for the date; an unreadable or rejected edition throws. */
export async function loadEdition(date: string, demo: boolean, revision: number | null = null): Promise<Paper | null> {
  if (PROPOSED && !demo) return getEdition(date, revision)
  if (revision !== null) return null // Published files keep one version.
  const response = await fetch(demo ? "/desk-demo.json" : `/editions/${date}.json`, { cache: "no-store" })
  // A static host answers a missing file with 404 or with the application page.
  if (response.status === 404 || response.headers.get("content-type")?.includes("text/html")) return null
  if (!response.ok) throw new Error(`Edition request failed with ${response.status}`)
  return toPaper(readDaily(await response.json(), demo, date))
}
