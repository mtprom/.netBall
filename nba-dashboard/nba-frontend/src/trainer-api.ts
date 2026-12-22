import type { Decision, ScoringSummary } from "./trainer-choice"

type Vote = Omit<Decision, "trialIndex" | "swapped">
type State = {
  revision: string
  pairs: { anonymous: boolean, left: ScoringSummary, right: ScoringSummary }[]
  decisions: Vote[]
}

export async function trainerRequest(token: string, revision?: string, decision?: Decision, feedback = false) {
  const headers = { Authorization: `Bearer ${token}`, "Content-Type": "application/json" }
  const body = decision && JSON.stringify({
    revision, requestId: crypto.randomUUID(), trialIndex: decision.trialIndex,
    choice: feedback ? undefined : decision.choice,
    reason: decision.reason, leftFlags: decision.leftFlags, rightFlags: decision.rightFlags,
  })
  const response = await fetch("/api/private/trainer", {
    headers, body, method: decision ? "POST" : "GET", redirect: "error", cache: "no-store",
  })
  if (!response.ok) throw new Error("Trainer unavailable")
  const state: State = await response.json()
  return {
    revision: state.revision,
    pairs: state.pairs.map(({ anonymous, left, right }, trialIndex) =>
      ({ anonymous, trialIndex, swapped: false, pair: [left, right] })),
    decisions: state.decisions.map((vote, trialIndex) => ({ ...vote, trialIndex, swapped: false })),
  }
}
