import type { Paper, Result, Story } from "../types/daily"
import { abbr } from "../data/teams"
import { parseTeam } from "./links"

const KEY = "netball.team-edition"

/** The team this reader follows, or null for the regular paper. Kept only in this browser. */
export function readTeamEdition(): number | null {
  try { return parseTeam(localStorage.getItem(KEY)) } catch { return null }
}

export function writeTeamEdition(id: number | null) {
  try {
    if (id === null) localStorage.removeItem(KEY)
    else localStorage.setItem(KEY, abbr(id))
  } catch { /* The choice lasts until the page closes. */ }
}

/** The paper's own story about a team comes before the one written only for its edition. */
export const teamStory = (paper: Paper, team: number): Story | null =>
  [...paper.stories, ...paper.readingRoom ?? [], ...paper.teamStories ?? []].find(story => story.teamId === team) ?? null

/** The paper with the team's story in front. The regular stories follow it. */
export const teamPaper = (paper: Paper, story: Story): Paper =>
  ({ ...paper, stories: [story, ...paper.stories.filter(other => other.id !== story.id)] })

/** True only when the edition proves the team didn't play. A gap in the facts is not a night off. */
export function satOut(paper: Paper, team: number, finals: Result[]): boolean {
  if (teamStory(paper, team) || finals.some(game => game.homeTeamId === team || game.visitorTeamId === team)) return false
  return paper.schedule === "confirmedEmpty" || paper.teamStories !== null
}
