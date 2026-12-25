import assert from "node:assert/strict"
import { test } from "node:test"
import { fileURLToPath } from "node:url"
import { createServer } from "vite"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({ root, configFile: false, envFile: false, server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true } })
const a = await vite.ssrLoadModule("/src/lib/archive.ts")
const f = await vite.ssrLoadModule("/src/lib/franchise.ts")
const { TEAM_INFO } = await vite.ssrLoadModule("/src/data/teams.ts")
await vite.close()

const cell = (seasonYear, month, wins, losses) => ({ seasonYear, month, wins, losses, winPct: wins + losses ? wins / (wins + losses) : null })
const season = (seasonYear, wins, gameCount) => ({ seasonYear, gameCount, winPct: Math.round((wins / gameCount) * 1000) / 1000 })
const OKC = 1610612760, CHA = 1610612766, NOP = 1610612740, SAS = 1610612759, LAC = 1610612746

test("the total record is weighted by games and survives rounded rates", () => {
  assert.deepEqual(a.totalRecord([season(2011, 1, 3), season(2012, 60, 82)]), { wins: 61, losses: 24 })
  for (let games = 1; games <= 82; games++) for (let wins = 0; wins <= games; wins++) assert.equal(a.totalRecord([season(2000, wins, games)]).wins, wins)
  assert.equal(a.totalRecord([]), null)
  assert.deepEqual(a.totalRecord([season(2020, 0, 4)]), { wins: 0, losses: 4 })
})

test("months outside the usual calendar get a column only when they hold games", () => {
  assert.deepEqual(a.monthColumns([cell(2023, 10, 1, 1), cell(2023, 5, 0, 0)]), [10, 11, 12, 1, 2, 3, 4])
  assert.deepEqual(a.monthColumns([cell(2019, 8, 0, 2), cell(2020, 5, 3, 1), cell(2019, 7, 1, 0)]), [10, 11, 12, 1, 2, 3, 4, 5, 7, 8])
})

test("a month belongs to the right calendar year", () => {
  assert.equal(a.monthText(2024, 1), "Jan 2025")
  assert.equal(a.monthText(2024, 12, "long"), "December 2024")
  assert.equal(a.monthKey(2019, 8), "2020-08")
})

test("the best month needs five games and settles ties", () => {
  assert.equal(a.bestMonth([cell(2023, 10, 3, 0)]), null)
  const pick = cells => { const best = a.bestMonth(cells); return a.monthKey(best.seasonYear, best.month) }
  assert.equal(pick([cell(2023, 10, 3, 0), cell(2023, 11, 9, 5), cell(2023, 12, 4, 4)]), "2023-11")
  assert.equal(pick([cell(2022, 1, 5, 0), cell(2023, 1, 12, 0)]), "2024-01")
  assert.equal(pick([cell(2022, 1, 5, 5), cell(2023, 1, 5, 5)]), "2024-01")
})

test("no games is not zero wins", () => {
  assert.equal(a.played(cell(2020, 10, 0, 0)), false)
  assert.equal(a.played(undefined), false)
  assert.equal(a.played(cell(1997, 11, 0, 14)), true)
  assert.equal(a.shadeOf(0), 0)
  assert.deepEqual([0.19, 0.2, 0.6, 0.8, 1].map(a.shadeOf), [0, 1, 3, 4, 4])
})

test("games missing from the grid are counted by season", () => {
  assert.deepEqual(a.outsideGrid([cell(2019, 3, 5, 5), cell(2020, 1, 4, 4)], [season(2019, 9, 18), season(2020, 4, 8)]), { games: 8, seasons: [2019] })
  assert.deepEqual(a.outsideGrid([], []), { games: 0, seasons: [] })
})

test("franchises carry the name they used that season", () => {
  assert.equal(f.identityIn(OKC, 2007).fullName, "Seattle SuperSonics")
  assert.equal(f.identityIn(OKC, 2008).fullName, "Oklahoma City Thunder")
  assert.deepEqual([2001, 2002, 2003, 2004, 2013, 2014].map(year => f.identityIn(CHA, year)?.name ?? null), ["Hornets", null, null, "Bobcats", "Bobcats", "Hornets"])
  assert.deepEqual([2001, 2002, 2005, 2007, 2013].map(year => f.identityIn(NOP, year)?.abbreviation ?? null), [null, "NOH", "NOK", "NOH", "NOP"])
  assert.deepEqual([1996, 2014, 2015].map(year => f.identityIn(LAC, year).fullName), ["Los Angeles Clippers", "Los Angeles Clippers", "LA Clippers"])
  assert.equal(f.identityIn(1, 2020), null)
})

test("the heading uses the latest name in the range and lists the others", () => {
  assert.deepEqual(f.headingFor(SAS, 1996, 2026), { name: "San Antonio Spurs", note: null })
  assert.deepEqual(f.headingFor(OKC, 1996, 2026), { name: "Oklahoma City Thunder", note: "Includes the Seattle SuperSonics (1996–97 to 2007–08)." })
  assert.deepEqual(f.headingFor(OKC, 2000, 2000), { name: "Seattle SuperSonics", note: "Now the Oklahoma City Thunder." })
  assert.deepEqual(f.headingFor(CHA, 2000, 2020), { name: "Charlotte Hornets", note: "Includes the Charlotte Bobcats (2004–05 to 2013–14)." })
  assert.equal(f.headingFor(CHA, 1999, 2005).note, "Includes the Charlotte Hornets (1999–00 to 2001–02).")
  assert.equal(f.headingFor(NOP, 2003, 2008).note, "Now the New Orleans Pelicans. Includes the New Orleans/Oklahoma City Hornets (2005–06 to 2006–07).")
  assert.deepEqual(f.headingFor(NOP, 1996, 1999), { name: "New Orleans Pelicans", note: null })
})

test("each division holds five teams", () => {
  const sizes = {}
  for (const { division } of Object.values(TEAM_INFO)) sizes[division] = (sizes[division] ?? 0) + 1
  assert.deepEqual(sizes, { Atlantic: 5, Central: 5, Southeast: 5, Northwest: 5, Pacific: 5, Southwest: 5 })
})
