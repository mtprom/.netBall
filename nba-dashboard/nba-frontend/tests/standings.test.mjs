import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({ root, configFile: false, envFile: false, server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true } })
const s = await vite.ssrLoadModule("/src/lib/standings.ts")
await vite.close()

const [SAS, LAL, HOU, PHI, ATL] = [1610612759, 1610612747, 1610612745, 1610612755, 1610612737]
const row = (id, confRank, wins, losses, extra = {}) => ({ team: { id }, conference: id === PHI || id === ATL ? "East" : "West", confRank, wins, losses, winPct: 0, last10: "5-5", streak: "W 1", ...extra })
const ids = rows => rows.map(r => r.team.id)

test("sorting keeps official seeds and uses them to settle ties", () => {
  const rows = [row(HOU, 3, 16, 4), row(LAL, 2, 16, 4), row(SAS, 1, 15, 3)]
  assert.deepEqual(ids(s.inOrder(rows, "pct")), [SAS, LAL, HOU])
  assert.deepEqual(ids(s.inOrder(rows, "wins")), [LAL, HOU, SAS])
  assert.deepEqual(s.inOrder(rows, "wins").map(r => r.confRank), [2, 3, 1])
})

test("recent wins use the last seven, or the last ten when any row lacks them", () => {
  const seven = [row(SAS, 1, 9, 1, { lastSeven: ["W", "L"], last10: "9-1" }), row(LAL, 2, 8, 2, { lastSeven: ["W", "W"], last10: "8-2" })]
  assert.deepEqual(ids(s.inOrder(seven, "recent")), [LAL, SAS])
  assert.deepEqual(ids(s.inOrder([seven[0], row(LAL, 2, 8, 2, { last10: "8-2" })], "recent")), [SAS, LAL])
})

test("games behind handles halves, the leader and a team ahead on games", () => {
  const leader = row(SAS, 1, 17, 4)
  assert.equal(s.gapText(leader, leader), "–")
  assert.equal(s.gapText(row(LAL, 2, 16, 4), leader), "0.5")
  assert.equal(s.gapText(row(LAL, 2, 20, 6), leader), "+0.5")
  assert.equal(s.gapText(row(LAL, 2, 16, 4), null), "")
})

test("qualification rules follow the season", () => {
  assert.deepEqual(s.rulesFor(2026), { direct: 6, playIn: 10 })
  assert.equal(s.rulesFor(2019), null)
  assert.deepEqual(s.rulesFor(2018), { direct: 8, playIn: null })
})

test("cut lines need an unbroken official order", () => {
  const rows = Array.from({ length: 15 }, (_, i) => row(i + 1, i + 1, 30 - i, i))
  assert.deepEqual(s.cutsFor(rows, s.rulesFor(2026)), [6, 10])
  assert.deepEqual(s.cutsFor(rows.filter((_, i) => i !== 3), s.rulesFor(2026)), [])
  assert.deepEqual(s.cutsFor([...rows].reverse(), s.rulesFor(2026)), [])
})

test("the race story covers a lead, ties, a missing leader and an unplayed season", () => {
  const west = [row(SAS, 1, 17, 4), row(LAL, 2, 16, 4)], east = [row(PHI, 1, 16, 5), row(ATL, 2, 13, 6)]
  const both = s.raceStory([...west, ...east], null)
  assert.deepEqual(both.headline, ["San Antonio", "holds first."])
  assert.equal(both.copy, "The Spurs lead the West at 17–4. The Lakers are just half a game back. The 76ers lead the East at 16–5.")
  assert.equal(s.raceStory(east, "East").copy, "The 76ers lead the East at 16–5. The Hawks are 2 games back.")
  const level = s.raceStory([row(SAS, 1, 16, 4), row(LAL, 2, 16, 4)], "West")
  assert.equal(level.headline[1], "is level at the top.")
  assert.match(level.copy, /The Lakers have the same record, but the Spurs have the top seed\./)
  assert.equal(s.raceStory([...west, row(PHI, 1, 17, 4)], null).headline[0], "Two teams")
  assert.equal(s.raceStory([west[1], ...east], null), null)
  assert.equal(s.raceStory([row(SAS, 1, 0, 0)], "West"), null)
})

test("the table runs through the latest day any team has, and says nothing without one", () => {
  const rows = [row(SAS, 1, 9, 1), row(LAL, 2, 8, 2, { through: "2026-12-27" }), row(HOU, 3, 8, 2, { through: "2026-12-28" }), row(PHI, 1, 8, 2, { through: "2026-12-26" })]
  assert.equal(s.latestDay(rows), "2026-12-28")
  assert.equal(s.latestDay([rows[0]]), undefined)
  assert.equal(s.latestDay([]), undefined)
})
