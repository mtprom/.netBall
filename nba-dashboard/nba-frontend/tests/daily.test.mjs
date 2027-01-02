import { test } from "node:test"
import assert from "node:assert/strict"
import { execFileSync } from "node:child_process"
import { mkdtempSync, readFileSync, rmSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import { fileURLToPath } from "node:url"
import { allStories, readPublished } from "../src/api/daily.ts"

const dll = fileURLToPath(new URL("../../NbaDashboard.Worker/bin/Debug/net8.0/NbaDashboard.Worker.dll", import.meta.url))
const day = "2024-03-01"
function demo(scenario) {
  return JSON.parse(execFileSync("dotnet", [dll, "desk", "demo", day, scenario], { encoding: "utf8" }))
}

const paper = demo("complete").paper
const nba = { ...paper, source: "nba" }

test("off-page articles remain readable once and older files still open", () => {
  const [lead, ...readingRoom] = nba.stories
  const file = { ...nba, stories: [lead], readingRoom }
  const issue = readPublished(file, "nba")
  assert.deepEqual(issue.stories, [lead])
  assert.deepEqual(allStories(issue).slice(0, 3), nba.stories)
  assert.throws(() => readPublished({ ...file, readingRoom: [lead] }, "nba"))
  assert.throws(() => readPublished({ ...file, readingRoom: [null] }, "nba"))
  const older = { ...nba }
  delete older.readingRoom
  assert.deepEqual(readPublished(older, "nba").readingRoom, [])
})

test("the desk's published file reads whole, with articles, evidence and a stated source", () => {
  const read = readPublished(paper, "fictional", day)
  assert.deepEqual(read.stories.map(s => s.headline),
    ["Sam Rivers outscored his teammates 54–48", "Alex Lake scored 51", "SEA won by a single point"])
  assert.match(read.stories[0].body[0], /^FOX beat OAK 102–98\. Sam Rivers scored 54 points/)
  assert.equal(read.stories[0].evidence.rows.at(-1)[1], 102)
  assert.deepEqual(read.stories[0].sources, ["Fictional sample data."])
  assert.deepEqual(read.stories[2].figure, { value: "1", label: "Point margin" })
  assert.equal(read.finals.length, 3)
  assert.equal(demo("incomplete").paper, null)
})

test("made-up editions never reach a reader and real ones never pose as the demo", () => {
  assert.equal(readPublished(nba, "nba", day).edition, day)
  assert.throws(() => readPublished(paper, "nba", day))
  assert.throws(() => readPublished({ ...paper, reconstructed: true }, "nba", day))
  assert.throws(() => readPublished(nba, "fictional"))
  for (const source of [undefined, null, "", "real"]) assert.throws(() => readPublished({ ...paper, source }, "nba", day))
  assert.throws(() => readPublished(nba, "nba", "2024-03-02"))
  // The first public files had no version and no source.
  assert.throws(() => readPublished({ edition: day, gameDate: "2024-02-29", version: "abc", lead: {}, tagline: null }, "nba", day))
})

test("quiet, limited and unconfirmed editions read, and contradictions do not", () => {
  const empty = { ...nba, stories: [], finals: [], teamStories: null }
  const quiet = { ...empty, schedule: "confirmedEmpty" }
  const unconfirmed = { ...empty, status: "limited", schedule: "unconfirmed" }
  const limited = { ...nba, stories: [], teamStories: null, status: "limited", reason: "One of 3 box scores is still being checked." }
  assert.equal(readPublished(quiet, "nba", day).schedule, "confirmedEmpty")
  assert.equal(readPublished(unconfirmed, "nba", day).status, "limited")
  assert.equal(readPublished(limited, "nba", day).finals.length, 3)
  assert.equal(readPublished(empty, "nba", day).status, "complete")
  for (const bad of [{ ...quiet, finals: nba.finals }, { ...quiet, stories: nba.stories }, { ...unconfirmed, status: "complete" },
    { ...limited, reason: null }, { ...limited, stories: nba.stories }, { ...nba, reason: "Why" }, { ...quiet, schedule: "empty" }])
    assert.throws(() => readPublished(bad, "nba", day))
})

test("a game from an earlier year comes with any edition and must match the date", () => {
  const { game, ...rest } = nba.stories[0]
  const onThisDay = { ...rest, id: "old", related: [], game: { ...game, gameDate: "2006-03-01" } }
  const quiet = { ...nba, stories: [], finals: [], teamStories: null, schedule: "confirmedEmpty" }
  for (const file of [nba, quiet]) assert.equal(readPublished({ ...file, onThisDay }, "nba", day).onThisDay.id, "old")
  assert.equal(readPublished({ ...nba, onThisDay: { ...onThisDay, game: null } }, "nba", day).onThisDay.game, null)
  for (const bad of ["old", { ...onThisDay, game: { ...game, gameDate: "2006-03-02" } }, { ...onThisDay, game: { ...game, gameDate: day } },
    { ...onThisDay, id: nba.stories[0].id }, { ...onThisDay, headline: "" }, { ...onThisDay, related: [nba.stories[0].id] }])
    assert.throws(() => readPublished({ ...nba, onThisDay: bad }, "nba", day))
})

test("a story with broken facts is refused", () => {
  const art = { graphic: "breakout", scores: [10, 0, 54] }
  const charted = structuredClone(nba)
  charted.stories[0].art = art
  assert.deepEqual(readPublished(charted, "nba", day).stories[0].art, art)
  // Editions published before the "last time" line existed have no such field.
  delete charted.stories[0].lastTime
  assert.equal(readPublished(charted, "nba", day).stories[0].lastTime, undefined)
  for (const change of [
    s => { s.art = { ...art, scores: [54, 10] } },
    s => { s.art = { ...art, scores: [] } },
    s => { s.art = { ...art, graphic: "pie" } },
    s => { s.game.gameDate = "2024-02-28" },
    s => { s.game.id = "002demo002" },
    s => { s.game.overtimes = null },
    s => { s.game.homeScore = s.game.visitorScore },
    s => { s.teamId = 9 },
    s => { s.headline = "" },
    s => { s.body = [""] },
    s => { s.split.pop() },
    s => { s.evidence.rows[0].pop() },
    s => { s.evidence.rows[0][1] = null },
    s => { s.evidence.strong = 2 },
    s => { s.related = ["elsewhere"] },
    s => { s.id = nba.stories[1].id },
    s => { s.lastTime = "" },
    s => { s.lastTime = 5 },
  ]) {
    const altered = structuredClone(nba)
    change(altered.stories[0])
    assert.throws(() => readPublished(altered, "nba", day), String(change))
  }
})

test("season and career editions written by the worker read with their charts and tables", t => {
  const dir = mkdtempSync(join(tmpdir(), "season-replay-"))
  t.after(() => rmSync(dir, { recursive: true, force: true }))
  const file = join(dir, "edition.json"), careerFile = join(dir, "career.json"), teamFile = join(dir, "team.json")
  execFileSync("dotnet", [
    "test", "tests/NbaDashboard.Api.Tests", "--no-restore", "-m:1",
    "--filter", "FullyQualifiedName~ReplayPrintsALabeledPaper|FullyQualifiedName~ACareerHighLeads|FullyQualifiedName~ATeamsReportNames",
  ], { cwd: fileURLToPath(new URL("../../", import.meta.url)), stdio: "ignore", env: { ...process.env, SEASON_REPLAY_OUTPUT: file, PAST_SEASONS_OUTPUT: careerFile, TEAM_LAST_OUTPUT: teamFile } })
  const career = readPublished(JSON.parse(readFileSync(careerFile, "utf8")), "fictional", "2023-12-10")
  assert.match(career.stories[0].headline, /nearly doubled his regular-season career high, from 28 to 54/)
  assert.equal(career.onThisDay.game.gameDate, "2001-12-10")
  assert.match(career.stories[0].lastTime, /^This was the first regular-season 50-point game since February 3, 2019/)
  const teams = JSON.parse(readFileSync(teamFile, "utf8"))
  assert.match(readPublished(teams, "fictional", "2023-12-10").teamStories[0].lastTime, /^This was the first regular-season 40-point game for Boston/)
  // A paper from before team editions and the "last time" line has neither field.
  delete teams.teamStories
  for (const story of [...teams.stories, teams.onThisDay]) if (story) delete story.lastTime
  const older = readPublished(teams, "fictional", "2023-12-10")
  assert.equal(older.teamStories, null)
  assert.equal(older.stories[0].lastTime, undefined)
  const raw = JSON.parse(readFileSync(file, "utf8"))
  const paper = readPublished(raw, "fictional", "2023-12-10")
  assert.deepEqual(paper.stories.map(s => s.art.graphic).sort(), ["breakout", "drop", "run"])
  assert.ok(paper.stories.every(s => s.game && s.body.length && s.evidence.columns.length === 4))
  // This is the file that once opened on the public page as "Reconstructed" and nothing else.
  assert.equal(raw.reconstructed, true)
  assert.throws(() => readPublished(raw, "nba", "2023-12-10"))
})
