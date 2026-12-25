import { readDaily, type Edition, type Lead } from "./daily"
import { getEdition, PROPOSED } from "./pending"
import { TEAM_INFO } from "../data/teams"
import type { Paper, Story } from "../types/daily"

const GRAPHICS: Record<string, NonNullable<Story["art"]>["graphic"]> = { "season-high": "breakout", slump: "drop", streak: "run" }

/** The one number a story is about. A one-point win has no featured player. */
function figure({ angle, points }: Lead): Story["figure"] {
  if (points !== null) return { value: String(points), label: "Points" }
  return angle === "finish" ? { value: "1", label: "Point margin" } : null
}

function art({ angle, scores }: Lead): Story["art"] {
  const graphic = GRAPHICS[angle ?? ""]
  return graphic && scores ? { graphic, scores } : null
}

/** Presents a published edition file through the same page as a full edition. */
export function toPaper(edition: Edition): Paper {
  const { lead } = edition
  const printed = lead === null ? [] : [lead, ...(edition.briefs ?? [])]
  const stories = printed.map((lead, i): Story => {
    // Fictional demo teams and players have no page or color.
    const known = lead.teamId != null && lead.teamId in TEAM_INFO
    return {
      id: `${edition.edition}-${i === 0 ? "lead" : `brief-${i}`}`,
      place: "",
      headline: lead.headline,
      deck: i === 0 ? edition.tagline ?? "" : lead.result,
      body: [],
      game: null,
      resultText: lead.result,
      gameId: lead.gameId,
      teamId: known ? lead.teamId! : null,
      playerId: known ? lead.playerId ?? null : null,
      playerName: lead.player ?? null,
      figure: figure(lead),
      art: art(lead),
      split: lead.points === null || lead.teammates === null ? null : [{ label: "Featured player", value: lead.points }, { label: "Teammates", value: lead.teammates }],
      evidence: null,
      related: [],
      sources: [],
    }
  })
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
