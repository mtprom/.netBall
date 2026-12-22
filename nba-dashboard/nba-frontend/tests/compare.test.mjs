import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({ root, configFile: false, envFile: false, server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true } })
const compare = await vite.ssrLoadModule("/src/lib/compare.ts")
const { latestAppearances, perGame } = await vite.ssrLoadModule("/src/lib/appearances.ts")
const { withRecent } = await vite.ssrLoadModule("/src/lib/recent-players.ts")
await vite.close()

const game = (date, points, minutes = 30) => ({ date, points, minutes })

test("appearances skip games without minutes and come back newest first", () => {
  const games = [game("2026-11-01", 10), game("2026-11-05", 0, 0), game("2026-11-03", 20), game("2026-11-07", 5)]
  assert.deepEqual(latestAppearances(games, 2).map(entry => entry.date), ["2026-11-07", "2026-11-03"])
  assert.equal(perGame(latestAppearances(games, 5), "points"), 11.7)
  assert.equal(perGame([], "points"), null)
})

test("the difference matches the printed averages and names a tie", () => {
  assert.deepEqual(compare.difference([38.2, 27.6]), { amount: "10.6", leader: 0 })
  assert.deepEqual(compare.difference([0.1, 0.3]), { amount: "0.2", leader: 1 })
  assert.deepEqual(compare.difference([8.3, 8.3]), { amount: "0.0", leader: null })
})

test("sample text covers even, single and uneven windows", () => {
  const names = ["Rivers", "Lake"]
  assert.equal(compare.sampleText([5, 5], names), "over the last 5 appearances")
  assert.equal(compare.sampleText([1, 1], names), "over one appearance each")
  assert.equal(compare.sampleText([1, 5], names), "with 1 appearance for Rivers and 5 for Lake")
})

test("players who share a last name keep their full names", () => {
  assert.deepEqual(compare.shortNames(["Sam Rivers", "Luka Đurović"]), ["Rivers", "Đurović"])
  assert.deepEqual(compare.shortNames(["Jalen Williams", "Mark Williams Jr."]), ["Jalen Williams", "Mark Williams Jr."])
})

test("swapping or changing one side keeps the other player's request slot", () => {
  assert.deepEqual(compare.settle([null, null], [1, 2]), [1, 2])
  assert.deepEqual(compare.settle([1, 2], [2, 1]), [1, 2])
  assert.deepEqual(compare.settle([1, 2], [2, 3]), [3, 2])
  assert.deepEqual(compare.settle([1, 2], [null, 1]), [1, null])
  assert.deepEqual(compare.settle([1, 2], [3, 4]), [3, 4])
})

test("recent players hold one entry each, latest first, up to six", () => {
  const player = id => ({ id, name: `P${id}`, teamId: null, position: "" })
  let list = []
  for (const id of [1, 2, 3, 4, 5, 6, 7, 3]) list = withRecent(list, player(id))
  assert.deepEqual(list.map(entry => entry.id), [3, 7, 6, 5, 4, 2])
})
