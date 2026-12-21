import assert from "node:assert/strict"
import { readFileSync } from "node:fs"
import { practiceTrial, choose, addFeedback } from "../src/trainer-choice.ts"

const trials = JSON.parse(readFileSync(new URL("../src/trainer-trials.json", import.meta.url)))
const expected = JSON.parse(readFileSync(new URL("./trainer-choices.json", import.meta.url)))
const choices = ["Right", "Left", "Both", "Neither", "Skip"]
const actual = [false, true].flatMap(swapped => trials.map((trial, index) => {
  const display = practiceTrial(trial, index, swapped)
  assert.deepEqual(display.pair, swapped ? [trial.right, trial.left] : [trial.left, trial.right])
  const decision = choose(display, choices[index])
  if (index !== 1) return decision
  const data = new FormData()
  data.set("reason", "6")
  data.append("Left", "1")
  data.append("Left", "8")
  data.append("Right", "2")
  return addFeedback(decision, data)
}))
assert.deepEqual(actual, expected)
