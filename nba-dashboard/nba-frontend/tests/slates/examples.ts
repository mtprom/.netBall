// Fictional NBA regular season, frozen at 07:00 Chicago on each edition date.
export const quiet = {
  edition: "2024-03-01", gameDate: "2024-02-29", reconstructed: true,
  lead: null, schedule: "confirmedEmpty",
} as const

export const outage = {
  edition: "2024-03-02", gameDate: "2024-03-01", reconstructed: true,
  lead: null, schedule: "unconfirmed",
} as const

export const published = {
  edition: "2024-02-28", gameDate: "2024-02-27", reconstructed: false,
  lead: {
    headline: "Rivers scores 54", result: "OAK 98 · FOX 102",
    gameId: "sample-0227", points: 54, teammates: 48,
  },
} as const

export const replay = {
  ...published, reconstructed: true,
  lead: { ...published.lead, headline: "Fox wins by four" },
} as const
