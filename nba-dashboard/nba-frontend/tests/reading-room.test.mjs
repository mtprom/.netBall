import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { StaticRouter } from "react-router-dom/server.js"
import { createServer } from "vite"

const vite = await createServer({
  configFile: false, envFile: false, esbuild: { jsx: "automatic" },
  server: { middlewareMode: true, ws: false, hmr: false, watch: null },
  optimizeDeps: { noDiscovery: true },
})
const { publishedIssue } = await vite.ssrLoadModule("/src/pages/ReadingRoomPage.tsx")
const { ReadingRoom } = await vite.ssrLoadModule("/src/ReadingRoom.tsx")
const { readerPath } = await vite.ssrLoadModule("/src/lib/links.ts")
const { editionDate } = await vite.ssrLoadModule("/src/lib/format.ts")
const { readSaved, restoreStories, writeSaved } = await vite.ssrLoadModule("/src/lib/saved-stories.ts")
await vite.close()

const vale = {
  id: "2007-03-02-lead", place: "", headline: "Vale scores 30", deck: "", body: [], game: null,
  resultText: "Lake 100 · Dune 96", gameId: "a", teamId: 1610612760, playerId: 9, playerName: "Theo Vale",
  evidence: null, related: [], sources: [],
}
const paper = { edition: "2007-03-02", gameDate: "2007-03-01", schedule: "played", stories: [vale], finals: [] }
const render = (issue, selected = null) => renderToStaticMarkup(createElement(StaticRouter, { location: "/reading-room" },
  createElement(ReadingRoom, { issue: publishedIssue(issue), selected, select() {} })))

function storage(t, entries, denied = () => false) {
  const original = Object.getOwnPropertyDescriptor(globalThis, "localStorage")
  t.after(() => original ? Object.defineProperty(globalThis, "localStorage", original) : delete globalThis.localStorage)
  const store = new Map(entries)
  Object.defineProperty(globalThis, "localStorage", { configurable: true, value: {
    getItem: key => store.get(key) ?? null,
    setItem(key, value) { if (denied()) throw Error("quota"); store.set(key, value) },
  } })
}

test("a story uses the team's name of its day and adds nothing the file lacks", () => {
  const html = render(paper, vale.id)
  assert.match(html, /id="story-2007-03-02-lead" open=""/)
  assert.match(html, /Seattle SuperSonics/)
  assert.match(html, /compare\?a=theo-vale-9/)
  assert.doesNotMatch(html, /Thunder|See the evidence|Sources ·/)
  assert.equal(readerPath("2007-03-02", "a & b"), "/reading-room?date=2007-03-02&story=a+%26+b")
})

test("related stories name the shared game, and other links stay general", () => {
  const sameGame = { ...vale, id: "b", headline: "Lake wins late" }
  const elsewhere = { ...vale, id: "c", gameId: "z", headline: "Marsh scores 20", related: [vale.id] }
  const html = render({ ...paper, stories: [vale, sameGame, elsewhere] })
  const related = id => html.split(`id="story-${id}"`)[1].split("<details id=")[0].match(/<nav aria-label="Related stories">.*?<\/nav>/)?.[0]
  assert.match(related(vale.id), /More from Lake 100 · Dune 96.*Lake wins late/)
  assert.match(related("c"), /Related stories.*Vale scores 30/)
  assert.doesNotMatch(related("b"), /Marsh/)
})

test("an issue without stories says why and still prints the finals", () => {
  assert.match(render({ ...paper, stories: [], schedule: "confirmedEmpty" }), /No NBA games were scheduled for March 1, 2007/)
  assert.match(render({ ...paper, stories: [], finals: ["OAK 98 · FOX 102"] }), /No qualifying articles.*Final scores.*OAK 98 · FOX 102/)
})

test("saved stories and text size survive a reload, and a full browser keeps the old list", t => {
  let denied = false
  storage(t, [["netball:reading-room-text", "Larger"]], () => denied)
  const item = { edition: paper.edition, id: vale.id, title: vale.headline, place: "Seattle" }
  const other = { ...item, edition: "2007-03-05" }
  assert.equal(writeSaved([item]), true)
  assert.match(render(paper), /font-size:1.4em/)
  denied = true
  assert.equal(writeSaved([]), false)
  assert.deepEqual(readSaved(), [item])
  assert.deepEqual(restoreStories([other], [item, other]), [other, item])
})

test("an address without a usable date opens today's paper", () => {
  const today = "2026-12-25"
  assert.equal(editionDate("2026-12-20", today), "2026-12-20")
  for (const asked of [null, "", "bad", "2026-02-31", "2026-13-01", "2026-12-26"]) assert.equal(editionDate(asked, today), today)
})

test("a game from an earlier year is the last article", () => {
  const old = { ...vale, id: "old", headline: "Marsh scored 52 on this day in 1997" }
  const html = render({ ...paper, onThisDay: old }, "old")
  assert.ok(html.indexOf("Vale scores 30") < html.indexOf(`id="story-old" open`))
  // It never hides why last night has no story.
  assert.match(render({ ...paper, stories: [], schedule: "confirmedEmpty", onThisDay: old }), /No NBA games were scheduled for March 1, 2007.*1 article/)
  assert.match(render({ ...paper, stories: [], finals: ["OAK 98 · FOX 102"], onThisDay: old }), /1 article.*Final scores.*OAK 98/)
})
