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
  assert.match(html, /2024-03-01/)
  assert.equal(html.match(/<details id=/g).length, 11)
  for (const story of issue.articles.slice(0, 11)) {
    assert.ok(html.includes(story.headline) && html.includes(story.body))
  }
  const [rivers, reed] = issue.articles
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
