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

test("fictional paper covers all four scoring angles without images", async t => {
  const vite = await fixtureServer(t)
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

test("file attribution travels with the image until the delivery cutoff", async t => {
  const vite = await fixtureServer(t)
  const { Edition } = await vite.ssrLoadModule("/tests/art/Edition.tsx")
  const render = (at) => renderToStaticMarkup(createElement(Edition, { photo: "file", at }))
  const expiry = Date.parse("2024-03-02T00:00:00Z")
  const html = render(expiry - 1)
  assert.match(html, /<img .*alt="Illustration of Rivers’ red FOX jersey"/)
  assert.match(html, /<figcaption>File photo — Rivers’ FOX jersey at practice.*© Fictional Studio/)
  assert.doesNotMatch(html, /54<\/strong> points/)
  for (const at of [expiry, expiry + 1, NaN]) {
    assert.equal(render(at), renderToStaticMarkup(createElement(Edition)))
  }
})
