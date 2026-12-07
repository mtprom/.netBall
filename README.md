# .netBall

## Demo status

The hosted demo is currently offline. The source code remains available for review.

`.netBall` is an NBA analytics dashboard powered by `stats.nba.com` with a hosted demo at `nba.mtprom.dev` (currently offline).

It combines a .NET 8 Web API, a .NET worker for data ingestion, PostgreSQL for storage, and a React/Vite frontend for the UI. The app focuses on upcoming games, matchup context, standings, hot teams and players, and team and player history views built from ingested NBA data.


## Stack

- ASP.NET Core 8 Web API
- .NET worker service for NBA data ingestion
- PostgreSQL with Entity Framework Core 8
- React 18 + Vite + TypeScript + Tailwind CSS
- Recharts for analytics visualizations

## Notes

- The live backend is not deployed to a public cloud environment right now.
- Local changes in this repo do not affect the running server until they are deployed to the separate Linux box.
