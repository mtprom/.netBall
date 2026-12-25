import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({
  root, configFile: false, envFile: false,
  resolve: { alias: { "@": root + "src" } },
  server: { middlewareMode: true, ws: false, hmr: false, watch: null },
  optimizeDeps: { noDiscovery: true },
})
const { apiClient } = await vite.ssrLoadModule("/src/api/client.ts")
const { loadGame } = await vite.ssrLoadModule("/src/api/game-center.ts")
const { getResults, getRecentGames, getTeamAverages } = await vite.ssrLoadModule("/src/api/games.ts")
const { loadScoring } = await vite.ssrLoadModule("/src/api/hot.ts")
const { getEditions, getEdition, Unavailable } = await vite.ssrLoadModule("/src/api/pending.ts")
const { finalLabel } = await vite.ssrLoadModule("/src/components/results/results.ts")
await vite.close()

const address = { id: "0000000123", homeTeamId: 1, visitorTeamId: 2 }
const date = "2026-11-01"
const final = { ...address, gameDate: date, status: "Final", homeScore: 97, visitorScore: 90, overtimes: null }

test("stored routes work with Daily disabled", async () => {
  const calls = []
  const results = { gameDate: date, games: [final], coverage: "unknown", updatedAt: "2026-11-02T04:00:00Z", expected: null }
  apiClient.get = async (url, options) => {
    calls.push([url, options?.params])
    if (url.endsWith("/recent")) return { data: { teamId: 1, seasonYear: 2026, games: [final] } }
    if (url.endsWith("/scoring")) return { data: { window: 10, eligible: 0, through: null, players: [] } }
    return { data: url.endsWith("/results") ? results : [] }
  }
  assert.equal(await getResults(date), results)
  assert.deepEqual(await getRecentGames(1), [final])
  await getTeamAverages([2, 1])
  await loadScoring(10)
  await assert.rejects(getEdition(date), Unavailable)
  await assert.rejects(getEditions(), Unavailable)
  assert.deepEqual(calls, [
    ["/api/games/results", { date }],
    ["/api/teams/1/recent", { limit: 9 }],
    ["/api/teams/season-averages", { teamIds: "2,1" }],
    ["/api/hot/scoring", { window: 10 }],
  ])
  assert.equal(finalLabel(final), "Final")
})

test("only a missing stored final falls back to the schedule or recent meetings", async () => {
  const detail = "/api/games/" + address.id
  let status = 200
  let fallback = 0
  apiClient.get = async url => {
    if (url === detail) {
      if (status === 200) return { data: final }
      throw { isAxiosError: true, response: { status } }
    }
    fallback++
    const game = { ...address, date, status: "Scheduled" }
    if (url === "/api/games/upcoming") return { data: [{ game }] }
    assert.equal(url, "/api/teams/1/matchup/2")
    return { data: { games: [] } }
  }
  assert.equal(await loadGame(address), final)
  status = 500
  await assert.rejects(loadGame(address), error => error.response.status === 500)
  assert.equal(fallback, 0)
  status = 404
  assert.equal((await loadGame(address)).status, "Scheduled")
})
