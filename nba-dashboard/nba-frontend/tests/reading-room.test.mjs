import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { createServer } from "vite"

async function fixtureServer(t) {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null },
    optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  return vite
}

test("the dated library reaches past the editor's ten and stops at the publication boundary", async t => {
  const vite = await fixtureServer(t)
  const { ReadingRoom } = await vite.ssrLoadModule("/src/ReadingRoom.tsx")
  const { issue } = await vite.ssrLoadModule("/tests/reading-room/issue.ts")
  const render = articles => renderToStaticMarkup(createElement(ReadingRoom, { issue: { ...issue, articles } }))
  const html = render(issue.articles)
  assert.equal(html.match(/Save article/g).length, 11)
  assert.doesNotMatch(render([issue.articles[11]]), /Save article/)
  assert.match(html, /2024-03-01/)
  assert.equal(html.match(/<details id=/g).length, 11)
  for (const story of issue.articles.slice(0, 11)) {
    assert.ok(html.includes(story.headline) && html.includes(story.body))
  }
  const [rivers, reed] = issue.articles
  const related = story => render(issue.articles).split(`id="story-${story}"`)[1].split("<details id=")[0]
    .match(/More from .*?<\/nav>/)?.[0]
  assert.ok(related("rivers").includes("Fox 102, Oak 98") && related("rivers").includes(reed.headline))
  assert.ok(related("dune").includes("Vale lifts Dune"))
  assert.ok(!related("dune").includes(issue.articles[11].headline))
  assert.equal(related("harbor"), undefined)
  const keys = new Set(["2024-03-01:issue", "2024-03-01:marsh", "2024-03-02:vale"]
    .map(key => "netball:reading-room:" + key))
  const original = Object.getOwnPropertyDescriptor(globalThis, "localStorage")
  t.after(() => {
    if (original) Object.defineProperty(globalThis, "localStorage", original)
    else delete globalThis.localStorage
  })
  Object.defineProperty(globalThis, "localStorage", {
    configurable: true, value: { getItem: key => keys.has(key) ? "1" : null },
  })
  const restored = render([{ ...rivers, id: "issue" }, ...issue.articles.slice(1)])
  assert.match(restored, /<details id="story-issue">/)
  assert.equal(restored.match(/Remove from saved/g).length, 1)
  assert.ok(restored.split("</nav>")[0].includes(rivers.headline))
  assert.ok(!restored.includes(issue.articles[11].headline))
  assert.match(restored, /href="#issue">Back to 2024-03-01 issue/)
  assert.equal(restored.match(/>Clear saved list</g).length, 1)
  assert.match(restored, /<p role="status"><\/p>/)
  assert.doesNotMatch(restored, /Undo|Clear 1 saved/)
  keys.clear()
  assert.doesNotMatch(render(issue.articles), /Clear saved list|Undo/)
  assert.match(restored, /<div style="font-size:1em">/)
  globalThis.localStorage.getItem = key => key === "netball:reading-room-text" ? "Larger" : null
  assert.match(render([reed]), /checked="" value="Larger"\/>.*<div style="font-size:1.4em">/)
  globalThis.localStorage.getItem = () => "constructor"
  assert.match(render([reed]), /checked="" value="Standard"\/>.*<div style="font-size:1em">/)
  globalThis.localStorage.getItem = () => { throw new Error("denied") }
  assert.match(render([reed]), /<div style="font-size:1em">/)
  const proof = render([rivers])
  assert.match(proof, /<details><summary>How Fox scored<\/summary>/)
  assert.match(proof, /Sam Rivers · 54 points/)
  assert.match(proof, /Fox teammates · 102 − 54 = 48 points/)
  assert.match(proof, /Source · Fictional Fox–Oak box score, March 1, 2024/)
  assert.match(proof, /Show share of team points/)
  assert.match(proof, /Sam Rivers<.*54 points.*Fox teammates<.*48 points/)
  assert.doesNotMatch(render([reed]), /Show share/)
  for (const total of [0, 53]) {
    const evidence = { ...rivers.evidence, scoring: { ...rivers.evidence.scoring, total } }
    assert.doesNotMatch(render([{ ...rivers, evidence }]), /Show share/)
  }
  for (const evidence of [undefined, { ...rivers.evidence, source: " " },
    { ...rivers.evidence, figures: [] }, { ...rivers.evidence, figures: [" "] }]) {
    assert.doesNotMatch(render([{ ...rivers, evidence }]), /How Fox scored|Source ·|Show share/)
  }
  assert.equal(render([reed]).match(/<summary>/g).length, 1)
  const withheld = issue.articles[11]
  assert.ok(!html.includes(withheld.headline) && !html.includes(withheld.body))
  assert.match(render([withheld]), /No qualifying articles/)
})

test("browse only the requested fictional issue and skip gaps between editions", async t => {
  const vite = await fixtureServer(t)
  const { RoomReader } = await vite.ssrLoadModule("/tests/reading-room/RoomReader.tsx")
  const render = search => renderToStaticMarkup(createElement(RoomReader, { search }))
  const home = render("")
  assert.match(home, /Rivers outscores/)
  assert.match(home, /href="\?date=2024-02-28">Previous/)
  assert.match(home, /href="\?date=2024-03-02">Next/)
  assert.match(home, /type="date".*name="date".*value="2024-03-01"/)
  const first = render("?date=2024-02-28")
  assert.match(first, /disabled="">Previous/)
  assert.match(first, /href="\?date=2024-03-01">Next/)
  assert.match(first, /Lake wins in overtime/)
  assert.doesNotMatch(first, /Rivers outscores/)
  const last = render("?date=2024-03-02")
  assert.match(last, /disabled="">Next/)
  assert.match(last, /href="\?date=2024-03-01">Previous/)
  assert.match(last, /Vale scores 30/)
  const gap = render("?date=2024-02-29")
  assert.match(gap, /href="\?date=2024-02-28">Previous/)
  assert.match(gap, /href="\?date=2024-03-01">Next/)
  for (const search of ["?date=2024-02-29", "?date=", "?date=bad", "?date=2024-03-01&date=2024-03-02"]) {
    const missing = render(search)
    assert.match(missing, /Edition navigation/)
    assert.match(missing, /No fictional issue/)
    assert.doesNotMatch(missing, /<details|No qualifying articles/)
  }
})

test("legacy saves survive a failed import and merge by date and id", async t => {
  const vite = await fixtureServer(t)
  const { importStories, readSaved, restoreStories, writeSaved } = await vite.ssrLoadModule("/src/lib/saved-stories.ts")
  const original = Object.getOwnPropertyDescriptor(globalThis, "localStorage")
  t.after(() => {
    if (original) Object.defineProperty(globalThis, "localStorage", original)
    else delete globalThis.localStorage
  })
  const first = { edition: "2024-03-01", id: "vale", title: "Vale scores 30", place: "Dune" }
  const second = { ...first, edition: "2024-03-02" }
  const key = "netball:reading-room:2024-03-01:vale"
  const store = new Map([[key, "1"], ["netball.saved-stories.v1", JSON.stringify([second])]])
  let denied = true
  Object.defineProperty(globalThis, "localStorage", { configurable: true, value: {
    getItem: key => store.get(key),
    removeItem: key => store.delete(key),
    setItem(key, value) {
      if (denied) throw Error("quota")
      store.set(key, value)
    },
  } })
  assert.equal(importStories([first]), false)
  assert.equal(store.get(key), "1")
  assert.deepEqual(readSaved(), [second])
  denied = false
  assert.equal(importStories([first]), true)
  assert.equal(store.has(key), false)
  assert.deepEqual(readSaved(), [second, first])
  assert.deepEqual(restoreStories([second], [first, second]), [second, first])
  denied = true
  assert.equal(writeSaved([]), false)
  assert.deepEqual(readSaved(), [second, first])
})

test("a dated published headline uses the historical name and carries no invented body or evidence", async t => {
  const vite = await fixtureServer(t)
  const { StaticRouter } = await import("react-router-dom/server.js")
  const { publishedIssue } = await vite.ssrLoadModule("/src/pages/ReadingRoomPage.tsx")
  const { ReadingRoom } = await vite.ssrLoadModule("/src/ReadingRoom.tsx")
  const { readerPath } = await vite.ssrLoadModule("/src/lib/links.ts")
  const paper = { edition: "2007-03-02", gameDate: "2007-03-01", finals: ["Lake 100 · Dune 96"], stories: [{
    id: "2007-03-02-lead", place: "", headline: "Vale scores 30", deck: "", body: [], game: null,
    resultText: "Lake 100 · Dune 96", gameId: "a", teamId: 1610612760, playerId: 9, playerName: "Theo Vale",
    evidence: null, related: [], sources: [],
  }] }
  const issue = publishedIssue(paper)
  const selected = issue.articles[0].id
  const html = renderToStaticMarkup(createElement(StaticRouter, { location: readerPath(issue.date, selected) },
    createElement(ReadingRoom, { issue, selected, select() {} })))
  assert.match(html, /id="story-2007-03-02-lead" open=""/)
  assert.match(html, /Seattle SuperSonics/)
  assert.match(html, /compare\?a=theo-vale-9/)
  assert.doesNotMatch(html, /Thunder|See the evidence|Source ·|Final scores/)
  const empty = over => renderToStaticMarkup(createElement(ReadingRoom, { issue: publishedIssue({ ...paper, schedule: "played", stories: [], ...over }) }))
  assert.match(empty({}), /No qualifying articles.*Final scores · 2007-03-01.*Lake 100 · Dune 96/)
  const quiet = empty({ schedule: "confirmedEmpty", finals: [] })
  assert.match(quiet, /No NBA games were scheduled for March 1, 2007/)
  assert.doesNotMatch(quiet, /No qualifying|Final scores/)
  assert.doesNotMatch(empty({ schedule: "unconfirmed", finals: [] }), /No NBA games|Final scores/)
  assert.equal(readerPath(issue.date, "a & b", 1), "/reading-room?date=2007-03-02&revision=1&story=a+%26+b")
})
