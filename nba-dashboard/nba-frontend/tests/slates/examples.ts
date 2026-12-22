// Fictional NBA regular season, frozen at 07:00 Chicago on each edition date.
export const quiet = {
  edition: "2024-03-01", gameDate: "2024-02-29", reconstructed: true,
  lead: null, schedule: "confirmedEmpty",
} as const

export const outage = {
  edition: "2024-03-02", gameDate: "2024-03-01", reconstructed: true,
  lead: null, schedule: "unconfirmed",
} as const
