import assert from "node:assert/strict"
import { test } from "node:test"
import { SECTIONS, sectionPath } from "../src/data/sections.ts"

test("the six sections keep their original addresses in reading order", () => {
  assert.deepEqual(SECTIONS.map(({ label, path }) => [label, path]), [
    ["Daily", "/"], ["Games", "/games"], ["Players", "/player-history"],
    ["Teams", "/history"], ["Hot", "/hot"], ["Standings", "/standings"],
  ])
})

test("aliases and detail pages highlight their parent section", () => {
  assert.equal(sectionPath("/compare"), "/player-history")
  assert.equal(sectionPath("/games/abc-at-def-123"), "/games")
  assert.equal(sectionPath("/daily"), "/")
  for (const { path } of SECTIONS) assert.equal(sectionPath(path), path)
})
