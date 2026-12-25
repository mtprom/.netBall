import assert from "node:assert/strict"
import { execFileSync } from "node:child_process"
import { mkdtempSync, readFileSync, rmSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { StaticRouter } from "react-router-dom/server.js"
import { createServer } from "vite"
import { readDaily, readPublished } from "../src/api/daily.ts"

const root = fileURLToPath(new URL("../", import.meta.url))

test("SQLite replays render the verified lead or the limited score list", async t => {
  // Use Vite's TSX loader in memory. No dev server, browser or HTTP requests.
  const vite = await createServer({
    root, configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null },
    optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  const { DailyView } = await vite.ssrLoadModule("/src/pages/DailyPage.tsx")
  assert.equal(typeof DailyView, "function")

  const dir = mkdtempSync(join(tmpdir(), "daily-replay-"))
  t.after(() => rmSync(dir, { recursive: true, force: true }))
  execFileSync("dotnet", [
    "test", "tests/NbaDashboard.Api.Tests", "--no-restore", "-m:1",
    "--filter", "FullyQualifiedName~DailyReplayTests",
  ], { cwd: join(root, ".."), stdio: "inherit", env: { ...process.env, NETBALL_REPLAY_OUTPUT: dir } })

  function render(scenario) {
    const raw = JSON.parse(readFileSync(join(dir, scenario + ".json"), "utf8"))
    const paper = readDaily(raw, true)
    const html = renderToStaticMarkup(createElement(StaticRouter, { location: "/daily?demo" },
      createElement(DailyView, { demo: true, paper, message: "" })))
    assert.match(html, /Fictional demo · Reconstructed/)
    assert.match(html, /2024-03-01/)
    return html
  }

  const complete = render("complete")
  assert.match(complete, /Sam Rivers outscored his teammates 54–48/)
  assert.match(complete, /OAK 98 · FOX 102/)
  assert.match(complete, /54 points by the featured player \+ 48 by teammates = 102 team points/)
  assert.match(complete, /2024-02-29 · Game 002demo001/)
  assert.doesNotMatch(complete, /Limited edition/)

  const limited = render("incomplete")
  assert.match(limited, /Limited edition/)
  assert.match(limited, /An advanced player row is missing/)
  assert.match(limited, /Final scores · 2024-02-29/)
  assert.deepEqual([...limited.matchAll(/<li[^>]*>([^<]+)<\/li>/g)].map(m => m[1]),
    ["OAK 98 · FOX 102", "BAY 107 · ELM 116", "SEA 109 · ASH 108"])
  assert.doesNotMatch(limited, /<details|Sam Rivers|Alex Lake|won by a single point/)
})

test("a season edition written by the worker reads with its charts and tables", t => {
  const dir = mkdtempSync(join(tmpdir(), "season-replay-"))
  t.after(() => rmSync(dir, { recursive: true, force: true }))
  const file = join(dir, "edition.json")
  execFileSync("dotnet", [
    "test", "tests/NbaDashboard.Api.Tests", "--no-restore", "-m:1",
    "--filter", "FullyQualifiedName~ReplayPrintsALabeledPaper",
  ], { cwd: join(root, ".."), stdio: "ignore", env: { ...process.env, SEASON_REPLAY_OUTPUT: file } })
  const raw = JSON.parse(readFileSync(file, "utf8"))
  const paper = readPublished(raw, "fictional", "2023-12-10")
  assert.deepEqual(paper.stories.map(s => s.art.graphic).sort(), ["breakout", "drop", "run"])
  assert.ok(paper.stories.every(s => s.game && s.body.length && s.evidence.columns.length === 4))
  // This is the file that once opened on the public page as "Reconstructed" and nothing else.
  assert.equal(raw.reconstructed, true)
  assert.throws(() => readPublished(raw, "nba", "2023-12-10"))
})
