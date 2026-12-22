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
  assert.equal(html.match(/<summary>/g).length, 11)
  for (const story of issue.articles.slice(0, 11)) {
    assert.ok(html.includes(story.headline) && html.includes(story.body))
  }
  const withheld = issue.articles[11]
  assert.ok(!html.includes(withheld.headline) && !html.includes(withheld.body))
  assert.match(render([withheld]), /No qualifying articles/)
})
