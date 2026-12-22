import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({ root, configFile: false, envFile: false, server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true } })
const slate = await vite.ssrLoadModule("/src/lib/slate.ts")
await vite.close()

const HOME = { id: 1610612765, name: "Pistons" }, AWAY = { id: 1610612743, name: "Nuggets" }
const entry = (game = {}, homeTeam = HOME, visitorTeam = AWAY) => ({ game: { id: "1", date: "2026-12-23T00:00:00.0000000Z", status: "Scheduled", homeTeamId: homeTeam.id, visitorTeamId: visitorTeam.id, homeScore: 0, visitorScore: 0, arena: "", ...game }, homeTeam, visitorTeam })
const MIDNIGHT = "2026-12-22T05:00:00.0000000Z"

test("tip times print in Central time, in winter and in summer", () => {
  assert.equal(slate.tipoff(entry()), "6:00 PM")
  assert.equal(slate.tipoff(entry({ date: "2026-04-11T00:00:00.0000000Z" })), "7:00 PM")
  assert.equal(slate.tipoff(entry({ date: "2026-12-22T18:00:00" })), "12:00 PM")
  assert.equal(slate.slateDay(entry({ date: "2026-12-23T03:30:00Z" })), "2026-12-22")
})

test("a missing tip time is never printed as midnight", () => {
  assert.equal(slate.whenText(entry({ date: MIDNIGHT })), "Time to be set")
  assert.equal(slate.whenText(entry({ tipoff: null })), "Time to be set")
  assert.equal(slate.phaseOf(entry({ date: "not a date" })), "tbd")
  assert.equal(slate.slateDay(entry({ date: "not a date" })), null)
})

test("0-0 in progress is not reported as a live game", () => {
  assert.equal(slate.phaseOf(entry({ status: "In Progress", date: MIDNIGHT })), "unconfirmed")
  assert.equal(slate.phaseOf(entry({ status: "In Progress", date: MIDNIGHT, homeScore: 2 })), "started")
  assert.equal(slate.phaseOf(entry({ status: "Postponed" })), "postponed")
})

test("the slate runs in tip order with unknown times and postponements last", () => {
  const games = [
    entry({ id: "off", status: "Postponed" }), entry({ id: "tbd", date: MIDNIGHT }), entry({ id: "late", date: "2026-12-23T03:00:00Z" }),
    entry({ id: "early" }), entry({ id: "live", status: "In Progress", date: MIDNIGHT, homeScore: 9 }), entry({ id: "over", status: "Final", date: MIDNIGHT, homeScore: 99 }),
  ]
  assert.deepEqual(slate.inTipOrder(games).map(x => x.game.id), ["over", "live", "early", "late", "tbd", "off"])
})

test("the feature is the best combined record and skips a postponed game", () => {
  const row = (id, winPct) => ({ team: { id }, winPct })
  const [a, b, c, d] = [1610612737, 1610612738, 1610612739, 1610612741].map(id => ({ id }))
  const rows = [row(a.id, 0.9), row(b.id, 0.8), row(c.id, 0.6), row(d.id, 0.5)]
  assert.equal(slate.featured([entry({ id: "x", status: "Postponed" }, a, b), entry({ id: "y" }, c, d)], rows).game.id, "y")
  assert.equal(slate.featured([entry({ id: "first" }), entry({ id: "second" })], []).game.id, "first")
  assert.equal(slate.featured([], rows), null)
})

test("preview facts state only what the inputs support", () => {
  const row = (wins, losses, confRank, conference, streak) => ({ wins, losses, confRank, conference, streak })
  assert.deepEqual(slate.previewFacts([{ team: AWAY, row: row(11, 7, 3, "West", "W 4"), off: 0 }, { team: HOME, row: row(12, 7, 11, "East", "L 1"), off: 0 }]), [
    "The Nuggets are 11–7, 3rd in the West, and the Pistons are 12–7, 11th in the East.",
    "The Nuggets have won 4 straight.",
    "Both teams played the night before.",
  ])
  assert.deepEqual(slate.previewFacts([{ team: AWAY, off: null }, { team: HOME, row: row(0, 0, 1, "East", ""), off: 2 }]), [])
  assert.equal(slate.daysOff("2026-12-21", "2026-12-22"), 0)
  assert.equal(slate.daysOff("2026-12-22", "2026-12-22"), null)
  assert.equal(slate.daysOff(null, "2026-12-22"), null)
})
