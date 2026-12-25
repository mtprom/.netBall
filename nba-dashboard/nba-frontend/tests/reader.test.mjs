import assert from "node:assert/strict"
import { test } from "node:test"
import { createServer } from "vite"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { StaticRouter } from "react-router-dom/server.js"

const vite = await createServer({ root: new URL("../", import.meta.url).pathname, configFile: false, envFile: false, esbuild: { jsx: "automatic" },
  server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true } })
const saved = await vite.ssrLoadModule("/src/lib/saved-stories.ts")
const { readerPath } = await vite.ssrLoadModule("/src/lib/links.ts")
const { toPaper } = await vite.ssrLoadModule("/src/api/editions.ts")
const { Article } = await vite.ssrLoadModule("/src/pages/ReadingRoomPage.tsx")
await vite.close()

const first = { edition: "2024-03-01", id: "a&b#", title: "First", place: "" }
const next = { ...first, edition: "2024-03-02", title: "Next" }

test("undo keeps newer saves, including repeated IDs on other dates", () => {
  assert.deepEqual(saved.restoreStories([next], [first, { ...next, title: "Old" }]), [next, first])
  const params = new URL(readerPath(first.edition, first.id), "http://localhost").searchParams
  assert.equal(params.get("story"), first.id)
  assert.equal(params.get("date"), first.edition)
})

test("a blocked write cannot change the reading list", t => {
  const storage = Object.getOwnPropertyDescriptor(globalThis, "localStorage")
  Object.defineProperty(globalThis, "localStorage", { configurable: true, value: {
    getItem: () => "[]", setItem() { throw new Error("Blocked") },
  } })
  t.after(() => {
    if (storage) Object.defineProperty(globalThis, "localStorage", storage)
    else delete globalThis.localStorage
  })
  const before = saved.readSaved()
  assert.equal(saved.writeSaved([first]), false)
  assert.equal(saved.readSaved(), before)
})

test("the reader exposes the whole edition and only supplied proof and relationships", () => {
  const paper = toPaper({ edition: first.edition, gameDate: "2024-02-29",
    lead: { headline: "Lead", result: "A 90 · B 88", gameId: "123", points: null, teammates: null } })
  const lead = paper.stories[0]
  lead.related = ["11", "absent"]
  for (let i = 1; i <= 11; i++) paper.stories.push({ ...lead, id: String(i), headline: "Brief " + i })
  const render = () => renderToStaticMarkup(createElement(StaticRouter, null, createElement(Article, { paper, story: lead })))
  const html = render()
  assert.equal([...html.matchAll(/href="\/reading-room\?/g)].length, 11)
  assert.match(html, /Related story/)
  assert.match(html, /Brief 11/)
  assert.doesNotMatch(html, /absent|See the evidence|Compare players/)
  lead.evidence = { title: "Points", sample: "One game", columns: ["PTS"], rows: [[20]] }
  lead.playerId = 42
  lead.playerName = "Sam Rivers"
  assert.match(render(), /See the evidence/)
  assert.match(render(), /compare\?a=sam-rivers-42/)
})

test("a legacy lead retains its scoring breakdown and game reference", () => {
  const paper = toPaper({ edition: first.edition, gameDate: "2024-02-29",
    lead: { headline: "Lead", result: "A 102 · B 98", gameId: "sample", points: 54, teammates: 48 } })
  const html = renderToStaticMarkup(createElement(StaticRouter, null, createElement(Article, { paper, story: paper.stories[0] })))
  assert.match(html, /54 points by the featured player \+ 48 by teammates = 102 team points/)
  assert.match(html, /2024-02-29 · Game sample/)
})
