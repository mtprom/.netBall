import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { StaticRouter } from "react-router-dom/server.js"
import { createServer } from "vite"

const base = { edition: "2024-03-01", gameDate: "2024-02-29", status: "complete", reason: null, reconstructed: true, note: null, stories: [], finals: [] }
const story = {
  id: "a", place: "Boston", headline: "Rivers scores 39", deck: "", body: [], game: null, gameId: "1", teamId: 1610612738,
  playerId: 1, playerName: "Sam Rivers", figure: { value: "39", label: "Points" }, split: null, evidence: null, related: [], sources: [],
}

test("front page keeps quiet days, outages, charts and corrections distinct", async t => {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  const { default: FrontPage } = await vite.ssrLoadModule("/src/components/daily/FrontPage.tsx")
  const { default: Correction } = await vite.ssrLoadModule("/src/components/daily/Correction.tsx")
  const html = element => renderToStaticMarkup(createElement(StaticRouter, { location: "/" }, element))
  const front = paper => html(createElement(FrontPage, { demo: false, paper: { ...base, ...paper } }))
  const note = revision => html(createElement(Correction, { paper: { ...base, revision }, onRevision() {} }))

  const quiet = front({ schedule: "confirmedEmpty" })
  assert.match(quiet, /Quiet day.*No NBA games were scheduled for February 29, 2024/)
  const outage = front({ schedule: "unconfirmed", status: "limited" })
  assert.match(outage, /Schedule unavailable.*could not verify the NBA schedule/)
  assert.doesNotMatch(outage, /Quiet day|No NBA games/)
  assert.match(front({}), /No lead story/)

  const scores = [17, 0, 4, 5, 4, 6, 6, 39]
  const chart = front({ stories: [{ ...story, art: { graphic: "breakout", scores } }] })
  assert.match(chart, /class="poster"/)
  const withBrief = { ...base, stories: [story, { ...story, id: "b" }] }
  assert.match(front(withBrief), /reading-room\?date=2024-03-01&amp;story=b/)
  const demo = html(createElement(FrontPage, { demo: true, paper: withBrief }))
  assert.match(demo, /class="brief"/)
  assert.doesNotMatch(demo, /reading-room/)
  assert.match(chart, /Previous 7 games · 6.0 average · High of 17/)
  // Too few games: the poster stands alone.
  const short = front({ stories: [{ ...story, art: { graphic: "breakout", scores: scores.slice(-4) } }] })
  assert.match(short, /class="poster"/)
  assert.doesNotMatch(short, /scoring-art/)

  const correction = { at: "2024-03-01T15:15:00Z", reason: "The scorer took back an assist.", facts: "Rivers had 2." }
  assert.match(note({ number: 2, latest: 2, correction }), /took back an assist.*Rivers had 2.*9:15\sAM CT.*View original issue/)
  const original = note({ number: 1, latest: 2, correction: null })
  assert.match(original, /Original issue.*View corrected issue/)
  assert.equal(note(undefined), "")
})

test("only confirmed nonempty results open Game Center from Ready", async t => {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  const { ResultsStatus } = await vite.ssrLoadModule("/src/components/results/ScoreStrip.tsx")
  const game = { id: "0099900001", visitorTeamId: 1610612738, homeTeamId: 1610612741 }
  const status = (coverage, games, expected, state = "ready") => renderToStaticMarkup(createElement(StaticRouter, {},
    createElement(ResultsStatus, { request: { data: { gameDate: base.gameDate, games, coverage, expected }, state, retry() {} } })))
  assert.match(status("complete", [game], 1), /1 game is ready.*bos-at-chi-0099900001.*Open Game Center/)
  assert.match(status("complete", [game, { ...game, id: "0099900002" }], 2), /2 games are ready/)
  assert.equal(status("complete", [], 0), "")
  assert.match(status("partial", [game], 4, "error"), /out of date.*1 of 4 finals/)
  assert.match(status("partial", [game], 4), /1 of 4 finals.*Refresh/)
  assert.match(status("unknown", [], null), /No finals are available.*Refresh/)
  assert.doesNotMatch(status("complete", [game], 1, "error"), /ready|Open Game Center/)
})

test("failed refreshes keep coverage counts with the stale data", async t => {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  const { default: StandingsNotice } = await vite.ssrLoadModule("/src/components/standings/StandingsNotice.tsx")
  const { default: LogNotice } = await vite.ssrLoadModule("/src/components/player-history/LogNotice.tsx")
  const failed = (component, data) => renderToStaticMarkup(createElement(component, { request: { state: "error", data, retry() {} } }))
  assert.match(failed(StandingsNotice, [{}, {}]), /refresh failed.*2 of 30 teams.*Refresh/)
  assert.match(failed(StandingsNotice, []), /refresh failed.*No team records/)
  const player = { playerName: "Sam Rivers" }
  assert.match(failed(LogNotice, { player, metrics: { totalGames: 25 }, gameLog: [{}, {}] }), /refresh failed.*2 of 25 games.*Refresh/)
})
