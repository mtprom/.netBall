import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createElement as h } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { MemoryRouter } from "react-router-dom"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({
  root, configFile: false, envFile: false, esbuild: { jsx: "automatic" }, resolve: { alias: { "@": root + "src" } },
  server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
})
const { default: Averages } = await vite.ssrLoadModule("/src/components/game-center/Averages.tsx")
const { default: HeadToHead } = await vite.ssrLoadModule("/src/components/games/HeadToHead.tsx")
await vite.close()

const [CHI, SAC] = [1610612741, 1610612758]
const team = (teamId, over) => ({ teamId, gamesPlayed: 4, boxScoreGames: 4, wins: 2, losses: 2, points: 110, allowed: 108.5, rebounds: 44, assists: 25, lastPlayed: null, through: null, ...over })
const averages = [team(CHI, { boxScoreGames: 0, rebounds: null, assists: null }), team(SAC)]

test("Game Center shows a dash for an average without box scores", () => {
  const html = renderToStaticMarkup(h(Averages, { ids: [CHI, SAC], averages, day: "2026-12-22", caption: "Compared" }))
  assert.match(html, /Points<\/th><td>110\.0<\/td><td>110\.0/)
  assert.match(html, /Rebounds<\/th><td>–<\/td><td>44\.0/)
})

test("a matchup draws a bar only when both teams have the average", () => {
  const side = id => ({ id, name: "Team", fullName: "Team", city: "", abbreviation: "", conference: "", division: "" })
  const game = { id: "1", date: "2026-12-22T00:00:00Z", status: "Scheduled", homeTeamId: SAC, visitorTeamId: CHI, homeScore: 0, visitorScore: 0, arena: "" }
  const html = renderToStaticMarkup(h(MemoryRouter, null, h(HeadToHead, { entry: { game, homeTeam: side(SAC), visitorTeam: side(CHI) }, standings: [], averages })))
  assert.equal(html.match(/class="metered"/g).length, 2)
  assert.match(html, /<td>–<\/td><th scope="row">Rebounds per game<\/th><td>44\.0/)
})
