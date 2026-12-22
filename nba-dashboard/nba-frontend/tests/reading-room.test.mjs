import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { createServer } from "vite"

test("the dated library reaches past the editor's ten and stops at the publication boundary", async t => {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null },
    optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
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
