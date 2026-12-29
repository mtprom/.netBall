import assert from "node:assert/strict"
import { execFileSync } from "node:child_process"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createElement as h } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { MemoryRouter } from "react-router-dom"
import { createServer } from "vite"
import { readPublished } from "../src/api/daily.ts"

const vite = await createServer({
  configFile: false, envFile: false, esbuild: { jsx: "automatic" },
  server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
})
const { readTeamEdition, satOut, teamPaper, teamStory, writeTeamEdition } = await vite.ssrLoadModule("/src/lib/team-edition.ts")
const { EditionPicker, NoTeamStory } = await vite.ssrLoadModule("/src/components/daily/TeamEdition.tsx")
const { default: FrontPage } = await vite.ssrLoadModule("/src/components/daily/FrontPage.tsx")
await vite.close()

const [BOS, CHI, SAC] = [1610612738, 1610612741, 1610612758]
const story = (id, teamId) => ({ id, teamId, place: "", headline: `Headline ${id}`, deck: "", body: [], game: null, resultText: "", gameId: "1", playerId: null, playerName: null, figure: null, split: null, art: null, evidence: null, related: [], sources: [] })
const paper = { edition: "2024-03-01", gameDate: "2024-02-29", status: "complete", schedule: "played", reason: null, reconstructed: false, note: null, finals: [], onThisDay: null, stories: [story("a", BOS)], teamStories: [story("b", CHI)] }
const html = element => renderToStaticMarkup(h(MemoryRouter, {}, element))

test("the desk's file carries checked team stories, and a bad one is refused", () => {
  const dll = fileURLToPath(new URL("../../NbaDashboard.Worker/bin/Debug/net8.0/NbaDashboard.Worker.dll", import.meta.url))
  const file = JSON.parse(execFileSync("dotnet", [dll, "desk", "demo", "2024-03-01", "complete"], { encoding: "utf8" })).paper
  const read = data => readPublished(data, "fictional").teamStories
  assert.equal(read(file).length, 3)
  const { teamStories, ...before } = file
  assert.equal(read(before), null)
  const [first] = teamStories
  for (const bad of [[{ ...first, teamId: null }], [first, { ...first, id: "x" }], [{ ...first, id: file.stories[0].id }], [{ ...first, related: ["nowhere"] }], "none"])
    assert.throws(() => read({ ...file, teamStories: bad }))
  assert.throws(() => read({ ...file, stories: [], finals: [], schedule: "confirmedEmpty" }))
})

test("the followed team leads and the regular stories follow", () => {
  assert.equal(teamStory(paper, BOS).id, "a")
  assert.deepEqual(teamPaper(paper, teamStory(paper, CHI)).stories.map(s => s.id), ["b", "a"])
  assert.deepEqual(teamPaper(paper, teamStory(paper, BOS)).stories.map(s => s.id), ["a"])
  const page = html(h(FrontPage, { demo: false, edition: "Bulls edition", paper: teamPaper(paper, teamStory(paper, CHI)) }))
  assert.match(page, /Bulls edition.*<h1[^>]*>Headline b.*class="brief".*Headline a/)
  assert.doesNotMatch(page, /The lead/)
})

test("a night off is stated only when the edition proves it", () => {
  assert.equal(satOut(paper, SAC, []), true)
  assert.equal(satOut(paper, CHI, []), false)
  assert.equal(satOut({ ...paper, teamStories: null }, SAC, []), false)
  assert.equal(satOut({ ...paper, schedule: "confirmedEmpty", stories: [], teamStories: null }, SAC, []), true)
  const final = { id: "1", gameDate: "2024-02-29", status: "Final", homeTeamId: SAC, visitorTeamId: BOS, homeScore: 99, visitorScore: 104, overtimes: 0 }
  assert.equal(satOut(paper, SAC, [final]), false)
  const note = (over, finals = []) => html(h(NoTeamStory, { team: SAC, paper: { ...paper, ...over }, finals, upcoming: [] }))
  assert.match(note({}), /Kings didn’t play on February 29/)
  const unknown = note({ teamStories: null }, [final])
  assert.match(unknown, /no Kings story.*Final: lost 104–99 against the Celtics/)
  assert.doesNotMatch(unknown, /didn’t play/)
})

test("the choice stays in this browser, and the regular paper is the default", t => {
  const store = new Map()
  t.after(() => delete globalThis.localStorage)
  Object.defineProperty(globalThis, "localStorage", { configurable: true, value: { getItem: k => store.get(k) ?? null, setItem: (k, v) => store.set(k, v), removeItem: k => store.delete(k) } })
  // A team picked for the history panel doesn't change the front page.
  store.set("netball.team", "BOS")
  assert.equal(readTeamEdition(), null)
  writeTeamEdition(CHI)
  assert.equal(readTeamEdition(), CHI)
  writeTeamEdition(null)
  assert.equal(readTeamEdition(), null)
  store.set("netball.team-edition", "nobody")
  assert.equal(readTeamEdition(), null)
  assert.doesNotMatch(html(h(EditionPicker, { team: null, onTeam() {} })), /Back to regular/)
  assert.match(html(h(EditionPicker, { team: CHI, onTeam() {} })), /Back to regular paper/)
})
