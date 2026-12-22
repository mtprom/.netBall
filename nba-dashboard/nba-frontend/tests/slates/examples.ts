// Fictional NBA regular season, frozen at 07:00 Chicago on each edition date.
export const quiet = {
  edition: "2024-03-01", gameDate: "2024-02-29", reconstructed: true,
  lead: null, schedule: "confirmedEmpty",
} as const

export const outage = {
  edition: "2024-03-02", gameDate: "2024-03-01", reconstructed: true,
  lead: null, schedule: "unconfirmed",
} as const

const finals = ["OAK 98 · FOX 102", "PINE 107 · ELK 99", "BAY 91 · ASH 96"] as const

export const published = {
  edition: "2024-02-28", gameDate: "2024-02-27", reconstructed: false, finals,
  briefs: [
    {
      headline: "Pine pulls away", result: finals[1], fact: "Pine broke a 95–95 tie with a 12–4 closing run.",
      checkpoint: "4:00 left in the fourth · PINE 95 · ELK 95",
      scoring: "Last four minutes · PINE 12 · ELK 4",
    },
    {
      headline: "Ash rallies past Bay", result: finals[2], fact: "Ash trailed by six entering the fourth quarter.",
      checkpoint: "After three quarters · BAY 75 · ASH 69",
      scoring: "Fourth quarter · BAY 16 · ASH 27",
    },
  ],
  fixtures: [
    {
      matchup: "FOX at PINE", tip: "2024-02-29T02:00:00Z", venue: "Summit Center",
      featured: true,
      preview: "Both teams won last night. Fox edged Oak by four, while Pine scored 12 of the last 16 points against Elk.",
    },
    {
      matchup: "ELK at BAY", tip: "2024-02-28T23:30:00Z", venue: "Harbor Arena",
      featured: false,
      preview: "Both teams lost last night. Elk gave up a 12–4 closing run, and Bay let a six-point lead slip away in the fourth.",
    },
  ],
  lead: {
    headline: "Rivers scores 54", result: finals[0],
    gameId: "sample-0227", points: 54, teammates: 48,
  },
} as const

export const replay = {
  ...published, reconstructed: true,
  lead: { ...published.lead, headline: "Fox wins by four" },
} as const

export const corrected = {
  ...published,
  lead: { ...published.lead, headline: "Rivers scores 53", points: 53, teammates: 49 },
  correction: {
    previous: published,
    timestamp: "2024-02-28T09:15:00-06:00",
    reason: "The scorer reassigned a free throw to a teammate.",
    facts: "That changes Rivers from 54 to 53 points and his teammates from 48 to 49.",
  },
} as const
