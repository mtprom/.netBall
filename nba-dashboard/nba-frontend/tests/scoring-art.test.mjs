import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { createServer } from "vite"

test("fictional paper covers all four scoring angles without images", async t => {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null },
    optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  const { Edition } = await vite.ssrLoadModule("/tests/art/Edition.tsx")
  const html = renderToStaticMarkup(createElement(Edition))
  assert.doesNotMatch(html, /<(img|image|picture)\b/)
  assert.equal(html.match(/<article>/g).length, 3)
  assert.match(html, /54<\/strong> points/)
  assert.match(html, /Sam Rivers · FOX · 2024-02-29/)
  assert.match(html, /Previous 5 games · 13.0 average · High of 18/)
  assert.match(html, /Previous 5 games · 10.0 average.*Last three · 20 \/ 25 \/ 24 pts/)
  assert.match(html, /Previous 5 games · 24.0 average.*Final game · 0 pts/)
  assert.match(html, /FOX at ELM/)

  const { ScoringArt } = await vite.ssrLoadModule("/src/components/ScoringArt.tsx")
  const midpoint = renderToStaticMarkup(createElement(ScoringArt, {
    graphic: "breakout", evidence: { scores: [...Array(19).fill(10), 17, 54] },
  }))
  assert.match(midpoint, /Previous 20 games · 10.4 average · High of 17/)
  for (const scores of [[10,10,10,10,20,20,20], [10,10,null,10,10,20,20,20]]) {
    assert.equal(renderToStaticMarkup(createElement(ScoringArt, {
      graphic: "run", evidence: { scores },
    })), "")
  }
})
