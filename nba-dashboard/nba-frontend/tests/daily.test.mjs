import { test } from "node:test"
import assert from "node:assert/strict"
import { execFileSync } from "node:child_process"
import { fileURLToPath } from "node:url"
import { readDaily, readPublished } from "../src/api/daily.ts"

const dll = fileURLToPath(new URL("../../NbaDashboard.Worker/bin/Debug/net8.0/NbaDashboard.Worker.dll", import.meta.url))
const day = "2024-03-01"
function example(scenario, command = "contract", date = day) {
  return JSON.parse(execFileSync("dotnet", [dll, "desk", command, date, scenario], { encoding: "utf8" }))
}

test("complete projection carries the ordered picks, scoring units and a team-only finish", () => {
  const raw = example("complete")
  const paper = readDaily(raw, true)
  assert.equal(paper.edition, day)
  assert.equal(paper.gameDate, "2024-02-29")
  assert.deepEqual(raw.stories.map(s => s.claim.predicate), ["share", "scoring", "finish"])
  assert.equal(paper.lead.headline, "Sam Rivers outscored his teammates 54–48")
  assert.equal(paper.lead.result, "OAK 98 · FOX 102")
  assert.equal(paper.lead.points + paper.lead.teammates, 102)
  assert.equal(raw.stories[2].claim.evidence.playerPoints, null)
  assert.equal(raw.stories[2].claim.value, 1)
  assert.throws(() => readDaily(raw, false))
})

test("missing advanced row leaves verified scores, no invented lead or quiet day", () => {
  const raw = example("incomplete")
  const paper = readDaily(raw, true)
  assert.equal(paper.lead, null)
  assert.equal(paper.results.length, 3)
  assert.equal(paper.results[1], "BAY 107 · ELM 116")
  assert.match(paper.reason, /advanced/i)
  assert.throws(() => readDaily(raw, false))
})

test("invalid versions, proof, scope and values cannot fall through to a usable lead", () => {
  const raw = example("complete")
  for (const change of [
    x => x.schemaVersion++,
    x => x.synthetic = false,
    x => x.status = "waiting",
    x => x.stories[0].claim.unit = "percent",
    x => x.stories[0].claim.proofStatus = "unknown",
    x => x.stories[0].claim.evidence.playerPoints = "54",
    x => x.stories[0].claim.evidence.snapshotId = "different",
    x => x.stories[0].claim.evidence.teamPoints = 103,
    x => x.stories[0].claim.value++,
    x => x.stories[0].claim.evidence.gameId = "002demo002",
    x => x.coverage[0].observed--,
    x => x.source.availableAt = "2024-03-01T16:00:00Z",
    x => x.cutoff = x.source.availableAt = "2024-03-02T13:00:00Z",
    x => x.cutoff = "2024-03-01T23:00:00Z",
    x => x.stories[2].claim.evidence.playerPoints = 0,
  ]) {
    const altered = structuredClone(raw)
    change(altered)
    assert.throws(() => readDaily(altered, true), String(change))
  }
})

test("Chicago mornings survive both DST transitions and nullable original availability", () => {
  for (const date of ["2024-03-10", "2024-11-03"]) {
    const raw = example("complete", "contract", date)
    raw.source.availableAt = null
    assert.equal(readDaily(raw, true).edition, date)
  }
})

const paper = example("complete", "demo").paper
const nba = { ...paper, source: "nba" }

test("the desk's published file reads whole, with articles, evidence and a stated source", () => {
  const read = readPublished(paper, "fictional", day)
  assert.deepEqual(read.stories.map(s => s.headline),
    ["Sam Rivers outscored his teammates 54–48", "Alex Lake scored 51", "SEA won by a single point"])
  assert.match(read.stories[0].body[0], /^FOX beat OAK 102–98\. Sam Rivers scored 54 points/)
  assert.equal(read.stories[0].evidence.rows.at(-1)[1], 102)
  assert.deepEqual(read.stories[0].sources, ["Fictional sample data."])
  assert.deepEqual(read.stories[2].figure, { value: "1", label: "Point margin" })
  assert.equal(read.finals.length, 3)
  assert.equal(example("incomplete", "demo").paper, null)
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
  const empty = { ...nba, stories: [], finals: [] }
  const quiet = { ...empty, schedule: "confirmedEmpty" }
  const unconfirmed = { ...empty, status: "limited", schedule: "unconfirmed" }
  const limited = { ...nba, stories: [], status: "limited", reason: "One of 3 box scores is still being checked." }
  assert.equal(readPublished(quiet, "nba", day).schedule, "confirmedEmpty")
  assert.equal(readPublished(unconfirmed, "nba", day).status, "limited")
  assert.equal(readPublished(limited, "nba", day).finals.length, 3)
  assert.equal(readPublished(empty, "nba", day).status, "complete")
  for (const bad of [{ ...quiet, finals: nba.finals }, { ...quiet, stories: nba.stories }, { ...unconfirmed, status: "complete" },
    { ...limited, reason: null }, { ...limited, stories: nba.stories }, { ...nba, reason: "Why" }, { ...quiet, schedule: "empty" }])
    assert.throws(() => readPublished(bad, "nba", day))
})

test("a story with broken facts is refused", () => {
  const art = { graphic: "breakout", scores: [10, 0, 54] }
  const charted = structuredClone(nba)
  charted.stories[0].art = art
  assert.deepEqual(readPublished(charted, "nba", day).stories[0].art, art)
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
  ]) {
    const altered = structuredClone(nba)
    change(altered.stories[0])
    assert.throws(() => readPublished(altered, "nba", day), String(change))
  }
})
