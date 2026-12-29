import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { createServer } from "vite"

const vite = await createServer({
  configFile: false, envFile: false, esbuild: { jsx: "automatic" },
  server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
})
const { default: Poster } = await vite.ssrLoadModule("/src/components/paper/Poster.tsx")
await vite.close()

const portrait = { name: "Sam Rivers", author: "A. Reader", year: 2024, licence: "CC BY 2.0", licenceUrl: null, sourceUrl: "https://commons.wikimedia.org/wiki/File:X.jpg", image: "/x.webp" }
const draw = props => renderToStaticMarkup(createElement(Poster, { teamId: 1610612738, value: "44", label: "Points", portrait: null, ...props }))
const dots = html => (html.match(/<circle/g) ?? []).length

test("a story shows its player, or one dot per point when there is no portrait", () => {
  const face = draw({ portrait })
  assert.match(face, /<img[^>]*src="\/x\.webp"[^>]*alt="Portrait of Sam Rivers"/)
  assert.equal(dots(face), 0)
  for (const value of ["1", "8", "40", "71", "100"]) assert.equal(dots(draw({ value })), Number(value))
})

test("nothing is counted in dots unless it is a player's points", () => {
  for (const [value, label] of [["32-12", "Record"], ["+6.4", "Points per game"], ["1", "Point margin"], [".700", "Win percentage"], ["23", "Guard"], ["0", "Points"], ["101", "Points"]]) {
    const html = draw({ value, label })
    assert.equal(dots(html), 0, value)
    assert.doesNotMatch(html, /beside/, value)
  }
})

test("the space waits empty while the portrait loads", () => {
  const html = draw({ portrait: undefined })
  assert.match(html, /class="poster beside"/)
  assert.doesNotMatch(html, /<img|<circle/)
})
