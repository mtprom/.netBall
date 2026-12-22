import { test } from "node:test"
import assert from "node:assert/strict"
import { execFileSync } from "node:child_process"
import { fileURLToPath } from "node:url"
import { readDaily } from "../src/api/daily.ts"

const dll = fileURLToPath(new URL("../../NbaDashboard.Worker/bin/Debug/net8.0/NbaDashboard.Worker.dll", import.meta.url))
const day = "2024-03-01"
function example(scenario, command = "contract", date = day) {
  return JSON.parse(execFileSync("dotnet", [dll, "desk", command, date, scenario], { encoding: "utf8" }))
}

test("complete projection carries the ordered picks, scoring units and a team-only finish", () => {
  const raw = example("complete")
  const paper = readDaily(raw, true, day)
  assert.equal(paper.edition, day)
  assert.equal(paper.gameDate, "2024-02-29")
  assert.deepEqual(raw.stories.map(s => s.claim.predicate), ["share", "scoring", "finish"])
  assert.equal(paper.lead.headline, "Sam Rivers outscored his teammates 54–48")
  assert.equal(paper.lead.result, "OAK 98 · FOX 102")
  assert.equal(paper.lead.points + paper.lead.teammates, 102)
  assert.equal(raw.stories[2].claim.evidence.playerPoints, null)
  assert.equal(raw.stories[2].claim.value, 1)
  assert.throws(() => readDaily(raw, false, day))
})

test("missing advanced row leaves verified scores, no invented lead or quiet day", () => {
  const raw = example("incomplete")
  const paper = readDaily(raw, true, day)
  assert.equal(paper.lead, null)
  assert.equal(paper.results.length, 3)
  assert.equal(paper.results[1], "BAY 107 · ELM 116")
  assert.match(paper.reason, /advanced/i)
  assert.throws(() => readDaily(raw, false, day))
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
    assert.throws(() => readDaily(altered, true, day), String(change))
  }
})

test("Chicago mornings survive both DST transitions and nullable original availability", () => {
  for (const date of ["2024-03-10", "2024-11-03"]) {
    const raw = example("complete", "contract", date)
    raw.source.availableAt = null
    assert.equal(readDaily(raw, true, day).edition, date)
  }
})

test("unversioned public and demo files retain their separate admission rules", () => {
  assert.equal(readDaily(example("complete", "demo"), true, day).lead.points, 54)
  assert.throws(() => readDaily(example("incomplete", "demo"), true, day))
  const lead = { headline: "A", result: "B", gameId: "002demo001", points: 54, teammates: 48 }
  const live = { edition: day, gameDate: "2024-02-29", version: "abc", lead, tagline: null }
  const demo = { ...live, synthetic: true, status: "published" }
  // A file from before charts existed still reads.
  assert.deepEqual(readDaily(live, false, day).lead,
    { ...lead, angle: undefined, playerId: null, player: null, teamId: null, scores: null })
  assert.equal(readDaily(demo, true, "2024-03-05").lead.points, 54)
  assert.throws(() => readDaily(live, true, day))
  assert.throws(() => readDaily(live, false, "2024-03-02"))
  assert.throws(() => readDaily(demo, false, day))
  assert.throws(() => readDaily({ ...demo, status: "waiting" }, true, day))
  assert.throws(() => readDaily({ ...demo, schemaVersion: 2 }, true, day))
  assert.throws(() => readDaily({ ...demo, lead: { ...lead, points: "54" } }, true, day))
})

test("a live file may carry briefs and a reconstructed label, and each brief is checked", () => {
  const lead = { headline: "A", result: "B", gameId: "0022300001", points: 60, teammates: 48 }
  const slump = { ...lead, headline: "C", points: 0, teammates: 90 }
  const live = { edition: day, gameDate: "2024-02-29", lead, briefs: [slump], reconstructed: true, tagline: null }
  const paper = readDaily(live, false, day)
  assert.equal(paper.briefs[0].headline, "C")
  assert.equal(paper.briefs[0].points, 0)
  assert.equal(paper.reconstructed, true)
  assert.deepEqual(readDaily({ ...live, briefs: undefined }, false, day).briefs, [])
  for (const briefs of [{}, [null], [{ ...slump, headline: "" }], [{ ...slump, points: -1 }]])
    assert.throws(() => readDaily({ ...live, briefs }, false, day))
  assert.throws(() => readDaily({ ...live, reconstructed: "yes" }, false, day))
})

test("a chart's scores must end on the headline score, and older files need no chart", () => {
  const lead = { headline: "A", result: "B", gameId: "0022300001", points: 60, teammates: 48,
    angle: "season-high", playerId: 1, player: "P", teamId: 1610612737, scores: [10, 0, 60] }
  const read = lead => readDaily({ edition: day, gameDate: "2024-02-29", lead, tagline: null }, false, day).lead
  assert.deepEqual(read(lead).scores, [10, 0, 60])
  assert.equal(read({ ...lead, scores: undefined, teamId: undefined, player: undefined }).scores, null)
  for (const change of [{ scores: [60, 10] }, { scores: [] }, { scores: [-1, 60] }, { scores: "60" }, { player: "" }, { teamId: "1" }])
    assert.throws(() => read({ ...lead, ...change }))
})
