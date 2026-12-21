export type ScoringSummary = {
  playerName: string | null
  points: number
  pregameAverage: number
  priorAppearances: number
}

export const controls = [
  ["Left", "←", "ArrowLeft"], ["Right", "→", "ArrowRight"],
  ["Both", "B", "b"], ["Neither", "N", "n"], ["Skip", "S", "s"],
] as const
export type Choice = typeof controls[number][0]

// The index and swap are relative to trainer-trials.json.
export function practiceTrial(trial: { anonymous: boolean, left: ScoringSummary, right: ScoringSummary },
  trialIndex: number, swapped: boolean) {
  const { anonymous, left, right } = trial
  return { trialIndex, swapped, anonymous, pair: swapped ? [right, left] : [left, right] }
}

export type Decision = {
  trialIndex: number
  swapped: boolean
  choice: Choice
  reason: number | null
  leftFlags: number
  rightFlags: number
}

export function choose({ trialIndex, swapped }: ReturnType<typeof practiceTrial>, choice: Choice): Decision {
  return { trialIndex, swapped, choice, reason: null, leftFlags: 0, rightFlags: 0 }
}

export function addFeedback(decision: Decision, data: FormData): Decision {
  const added = (side: string) => data.getAll(side).reduce<number>((bits, value) => bits | Number(value), 0)
  return {
    ...decision,
    reason: Number(data.get("reason")) || decision.reason,
    leftFlags: decision.leftFlags | added("Left"),
    rightFlags: decision.rightFlags | added("Right"),
  }
}
