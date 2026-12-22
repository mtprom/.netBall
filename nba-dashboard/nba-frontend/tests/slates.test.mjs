import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { StaticRouter } from "react-router-dom/server.js"
import { createServer } from "vite"
import { quiet, outage } from "./slates/examples.ts"
import { readDaily } from "../src/api/daily.ts"

test("only a confirmed empty schedule supports a day off", async t => {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null },
    optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  const { DailyView } = await vite.ssrLoadModule("/src/pages/DailyPage.tsx")
  function render(paper) {
    assert.throws(() => readDaily(paper, false, paper.edition))
    const html = renderToStaticMarkup(createElement(StaticRouter, { location: "/daily" },
      createElement(DailyView, { demo: true, paper, message: "" })))
    assert.match(html, /Fictional demo · Reconstructed/)
    assert.ok(html.includes(" / " + paper.edition))
    assert.doesNotMatch(html, /Final scores|Behind the headline|<ul/)
    return html
  }

  const dayOff = render(quiet)
  assert.match(dayOff, /No NBA games were scheduled for 2024-02-29/)
  assert.match(dayOff, /href="\/history"/)
  assert.doesNotMatch(dayOff, /unavailable/i)
  for (const paper of [outage, { ...quiet, schedule: "unconfirmed" }]) {
    const html = render(paper)
    assert.match(html, /Schedule unavailable/)
    assert.ok(html.includes("could not verify the NBA schedule for " + paper.gameDate))
    assert.doesNotMatch(html, /No NBA games|Quiet day/i)
  }
  const limited = renderToStaticMarkup(createElement(StaticRouter, { location: "/daily" },
    createElement(DailyView, { demo: true, paper: {
      edition: quiet.edition, gameDate: quiet.gameDate, lead: null,
      reason: "Missing player row", results: ["OAK 98 · FOX 102"],
    }, message: "" })))
  assert.match(limited, /Limited edition.*Missing player row.*Final scores.*OAK 98 · FOX 102/)
})
