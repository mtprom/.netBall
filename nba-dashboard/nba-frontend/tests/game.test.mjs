import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({ root, configFile: false, envFile: false, server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true } })
const g = await vite.ssrLoadModule("/src/lib/game.ts")
const links = await vite.ssrLoadModule("/src/lib/links.ts")
const { SOURCED } = await vite.ssrLoadModule("/dev/fixtures/sourced.ts")
await vite.close()

const NOW = Date.parse("2026-12-22T20:00:00Z")
const ago = minutes => new Date(NOW - minutes * 6e4).toISOString()
const game = (over = {}) => ({ ...SOURCED, ...over })
const scored = (away, home, over = {}) => game({ visitorPeriods: away, homePeriods: home, visitorScore: away.reduce((a, b) => a + b, 0), homeScore: home.reduce((a, b) => a + b, 0), ...over })
const line = (playerName, points, over = {}) => ({ playerId: 1, playerName, minutes: 30, points, rebounds: 0, assists: 0, steals: 0, blocks: 0, ...over })

test("a full game reads correctly from its quarters and box score", () => {
  const periods = g.periodsOf(SOURCED)
  assert.equal(periods.done, 4)
  assert.equal(g.swingText(SOURCED, periods), "The Bulls won the fourth quarter 33–20 and stretched a 3-point lead to 16.")
  assert.deepEqual(g.periodNote(SOURCED, periods, 1), { title: "The Bulls take the second quarter", text: "The Bulls outscored the Kings 33–24. The Bulls led 55–51 at halftime." })
  assert.equal(g.periodNote(SOURCED, periods, 3).text, "The Bulls outscored the Kings 33–20. The Bulls won 118–102.")
  assert.equal(g.scoreHeadline(SOURCED, "final"), "The Bulls win by 16")
  const best = g.topScorers(SOURCED.homePlayers, 118)
  assert.equal(g.leaderText(SOURCED.homeTeamId, best, true), "Ashdown led the Bulls with 33 points, 9 rebounds, 4 assists and 5 blocks.")
  assert.equal(g.boxState(SOURCED.visitorPlayers, 102), "complete")
})

test("the invented box score is consistent with itself", () => {
  for (const [players, margin] of [[SOURCED.homePlayers, 16], [SOURCED.visitorPlayers, -16]]) {
    const total = key => players.reduce((sum, player) => sum + player[key], 0)
    assert.equal(total("minutes"), 240)
    assert.equal(total("plusMinus"), margin * 5)
    for (const p of players) assert.equal(p.points, p.fieldGoalsMade * 2 + p.threePointersMade + p.freeThrowsMade, p.playerName)
  }
})

test("a score is live only while it is fresh", () => {
  const live = { status: "In Progress", homeScore: 80, visitorScore: 77 }
  assert.equal(g.stageOf(game({ ...live, updatedAt: ago(1) }), NOW), "live")
  assert.equal(g.stageOf(game({ ...live, updatedAt: ago(6) }), NOW), "delayed")
  assert.equal(g.stageOf(game({ ...live, updatedAt: null }), NOW), "delayed")
  assert.equal(g.stageOf(game({ status: "In Progress", homeScore: 0, visitorScore: 0, updatedAt: null }), NOW), "unconfirmed")
  assert.equal(g.stageOf(game({ status: "In Progress", homeScore: 0, visitorScore: 0, updatedAt: ago(1) }), NOW), "live")
  assert.equal(g.stageOf(game({ status: "Scheduled", tipoff: ago(-60) }), NOW), "scheduled")
  assert.equal(g.stageOf(game({ status: "Scheduled", tipoff: ago(40) }), NOW), "late")
  assert.equal(g.stageOf(game({ status: "Scheduled", tipoff: null }), NOW), "tbd")
})

test("quarters are held back unless they add up", () => {
  assert.equal(g.periodsOf(game({ homePeriods: [], visitorPeriods: [] })), null)
  assert.equal(g.periodsOf(game({ homePeriods: [22, 33, 30, 32] })), "mismatch")
  assert.equal(g.periodsOf(game({ homePeriods: [22, 33, 30] })), "mismatch")
  // Overtime cannot follow a fourth quarter that was not level.
  assert.equal(g.periodsOf(scored([25, 25, 25, 25, 10], [25, 25, 25, 24, 12])), "mismatch")
})

test("overtime is named in the notes and headline", () => {
  const two = scored([25, 25, 25, 25, 10, 6], [30, 20, 20, 30, 10, 9]), periods = g.periodsOf(two)
  assert.equal(g.periodNote(two, periods, 3).text, "The Bulls outscored the Kings 30–25. That left it 100–100 and forced overtime.")
  assert.deepEqual(g.periodNote(two, periods, 4), { title: "An even overtime", text: "Each team scored 10. That left it 110–110 and forced another overtime." })
  assert.equal(g.periodNote(two, periods, 5).title, "The Bulls take the second overtime")
  assert.equal(g.scoreHeadline(two, "final"), "The Bulls win by 3 in overtime")
})

test("the largest swing covers finished periods and every change of lead", () => {
  const text = (away, home, over) => { const x = scored(away, home, over); return g.swingText(x, g.periodsOf(x)) }
  assert.match(text([30, 20, 20, 20], [22, 40, 20, 20]), /turned an 8-point deficit into a 12-point lead/)
  assert.match(text([30, 20, 20, 21], [19, 28, 20, 20]), /won the first quarter 30–19 and led by 11 after it/)
  assert.match(text([22, 20, 20, 30], [20, 20, 40, 21]), /turned a 2-point deficit into an 18-point lead/)
  assert.match(text([20, 20, 20, 30], [20, 20, 35, 20]), /went from level to 15 ahead/)
  assert.match(text([25, 25, 20, 35], [18, 20, 32, 20]), /won the fourth quarter 35–20/)
  const live = { status: "In Progress", period: 2, clock: "3:00" }
  assert.match(text([20, 5], [24, 30], live), /first quarter 24–20/)
  assert.equal(text([20], [24], { ...live, period: 1 }), null)
  assert.equal(text([20, 20, 20, 20], [20, 20, 20, 20]), null)
})

test("the clock reads as a scoreboard does", () => {
  const at = (period, clock) => g.clockText(game({ period, clock }))
  assert.deepEqual([at(2, "0:00"), at(3, "0:00"), at(4, "7:38"), at(5, "1:02"), at(6, "0:00"), at(1, null), at(null, null)], ["Halftime", "End of Q3", "Q4 7:38", "OT 1:02", "End of 2OT", "Q1", null])
})

test("leaders wait for a complete box score and ties are shared", () => {
  assert.deepEqual(g.topScorers([line("Sam Rivers", 20)], 21), [])
  const tied = g.topScorers([line("Sam Rivers", 20), line("Alex Lake Jr.", 20), line("Jo Nwosu", 1)], 41)
  assert.equal(g.leaderText(1610612741, tied, true), "Rivers and Lake each scored 20 for the Bulls.")
  assert.equal(g.lineText(line("A", 1, { rebounds: 1, blocks: 2 })), "1 point and 1 rebound")
})

test("game addresses keep the teams and the id", () => {
  assert.equal(links.gamePath(SOURCED), "/games/sac-at-chi-0099900001")
  assert.deepEqual(links.parseGame("sac-at-chi-0099900001"), { id: "0099900001", visitorTeamId: 1610612758, homeTeamId: 1610612741 })
  assert.deepEqual(links.parseGame("0099900001"), { id: "0099900001", visitorTeamId: null, homeTeamId: null })
  assert.equal(links.parseGame("nonsense"), null)
  assert.equal(links.parseGame("sac-at-chi-12"), null)
})
