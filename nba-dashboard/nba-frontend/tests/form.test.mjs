import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({ root, configFile: false, envFile: false, server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true } })
const form = await vite.ssrLoadModule("/src/lib/form.ts")
await vite.close()

const jump = (playerName, ptsDelta, ptsAvg = 20) => ({ playerId: 1, playerName, team: { id: 1 }, gamesPlayed: 5, ptsAvg, baselinePtsAvg: ptsAvg - ptsDelta, ptsDelta })
const row = (id, streak, extra = {}) => ({ team: { id }, streak, wins: 15, losses: 10, winPct: 0.6, ...extra })

test("jumps rank by points gained and leave out declines", () => {
  const players = [jump("A", -4), jump("B", 2), jump("C", 0), jump("D", 9.1), jump("E", 2, 25), jump("F", 1), jump("G", 3), jump("H", 0.5)]
  assert.deepEqual(form.topJumps(players).map(p => p.playerName), ["D", "G", "E", "B", "F"])
  assert.deepEqual(form.topJumps([jump("A", -1)]), [])
})

test("streaks keep the five longest, break ties by win rate and count the rest", () => {
  const { runs, more } = form.winningRuns([row(1, "W3"), row(2, "L 6"), row(3, "W 11"), row(4, "W1"), row(5, "W3", { winPct: 0.7 }), row(6, "W2"), row(7, "W4"), row(8, "W2"), row(9, "")])
  assert.deepEqual(runs.map(r => r.row.team.id), [3, 7, 5, 1, 6])
  assert.equal(more, 1)
})

test("form without a last-seven feed shows only what the streak proves", () => {
  assert.equal(form.formOf(row(1, "W3")).join(""), "LWWW")
  assert.equal(form.formOf(row(1, "L2")).join(""), "WLL")
  assert.equal(form.formOf(row(1, "W9")).join(""), "WWWWWWW")
  assert.equal(form.formOf(row(1, "W3", { wins: 3, losses: 0 })).join(""), "WWW")
  assert.equal(form.formOf(row(1, "")).join(""), "")
  assert.equal(form.formOf(row(1, "W2", { lastSeven: ["W", "W", "L", "L", "L", "W", "W"] })).join(""), "WWLLLWW")
})

test("headlines use the surname without a suffix", () => {
  assert.equal(form.surname("Jaren Jackson Jr."), "Jackson")
  assert.equal(form.surname("Shai Gilgeous-Alexander"), "Gilgeous-Alexander")
  assert.equal(form.surname("Nenê"), "Nenê")
})
