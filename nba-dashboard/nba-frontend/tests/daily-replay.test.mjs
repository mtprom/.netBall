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
import { readDaily } from "../src/api/daily.ts"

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
    const paper = readDaily(raw, true, "2024-03-01")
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
