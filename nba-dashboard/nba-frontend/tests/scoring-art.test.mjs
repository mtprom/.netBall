import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { createServer } from "vite"

test("each chart labels its games and refuses too few scores", async t => {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  const { ScoringArt } = await vite.ssrLoadModule("/src/components/ScoringArt.tsx")
  const draw = (graphic, scores) => renderToStaticMarkup(createElement(ScoringArt, {
    graphic, evidence: { player: "Sam Rivers", team: "FOX", date: "2024-02-29", color: "#963119", scores },
  }))
  assert.match(draw("breakout", [11, 14, 9, 18, 13, 54]), /Previous 5 games · 13.0 average · High of 18.*Sam Rivers · FOX · 2024-02-29/)
  assert.match(draw("breakout", [...Array(19).fill(10), 17, 54]), /Previous 20 games · 10.4 average · High of 17/)
  assert.match(draw("run", [8, 14, 12, 6, 10, 20, 25, 24]), /Previous 5 games · 10.0 average.*Last three · 20 \/ 25 \/ 24 pts/)
  assert.match(draw("drop", [22, 25, 28, 21, 24, 0]), /Previous 5 games · 24.0 average.*This game · 0 pts/)
  for (const scores of [[10, 10, 10, 10, 20, 20, 20], [10, 10, null, 10, 10, 20, 20, 20]]) assert.equal(draw("run", scores), "")
})
