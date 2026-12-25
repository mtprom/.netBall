# .netBall

.netBall is an NBA analytics dashboard for exploring team history, tracking player performance, and previewing matchups. It pairs a React and TypeScript frontend with an ASP.NET Core 8 API, a .NET background worker, and PostgreSQL.

The hosted dashboard is currently offline. You can [preview a fictional game recap](#preview-a-fictional-game-recap) or [run the scoring analysis](#run-the-scoring-analysis) locally without a database or NBA credentials.

## Explore the dashboard

- **Team history** opens on the homepage. Compare scoring trends and home vs. road win rates across seasons, then narrow the view to one team's place in the league.
- **Player history** connects season averages and usage trends to individual game logs. Look up a player and inspect their best and worst games over a selected period.
- **Game previews** put upcoming matchups alongside previous meetings and player season averages.
- **Standings and recent form** show where teams rank and which players and teams have been on a hot streak.

## Daily · Finding the story behind the score

**When is a 39-point game more surprising than a 50-point game?** When a player who averages six scores 39, and the other player has reached 50 in every game so far. Daily's [ranking](nba-dashboard/NbaDashboard.Core/Editorial/ScoringRanking.cs) puts the reserve first.

Each morning it compares last night's scorers with their own season and looks for new highs, slumps and hot streaks. A player is only written about when every stored game matches the NBA's season log.

### Preview a fictional game recap

The preview prints a made-up night with the [headline rules](nba-dashboard/NbaDashboard.Core/Editorial/MorningPaper.cs) the paper uses. It has one night of games, so it shows no season comparisons.

From the repository root, use Bash, the .NET 8 SDK, Node.js, and npm.

```sh
cd nba-dashboard
npm ci --prefix nba-frontend
mkdir -p nba-frontend/public
./ops/demo > nba-frontend/public/desk-demo.json
npm run dev --prefix nba-frontend
```

Open `/daily?demo` on the local URL printed by Vite, usually [localhost:5173/daily?demo](http://localhost:5173/daily?demo). The lead features Sam Rivers scoring 54 points while his teammates combine for 48. Only the Daily preview uses this sample. Other dashboard pages require the API and a populated database.

Remove the generated `desk-demo.json` from `nba-frontend/public` before building for production.

## How the data reaches the dashboard

| Component | Responsibility |
| --- | --- |
| [.NET worker](nba-dashboard/NbaDashboard.Worker/) | Retrieves NBA stats from `stats.nba.com`, backfills historical games, and refreshes standings and scoreboard data. |
| [Infrastructure](nba-dashboard/NbaDashboard.Infrastructure/) | Maps game, team, and player records to PostgreSQL with Entity Framework Core 8. |
| [Core](nba-dashboard/NbaDashboard.Core/) | Defines the basketball data model and the rules for discovering and ranking stories. |
| [ASP.NET Core API](nba-dashboard/NbaDashboard.Api/Controllers/) | Serves matchup history, player and team analytics, standings, and recent performance. |
| [React frontend](nba-dashboard/nba-frontend/src/) | Renders interactive charts and filters with TypeScript, Recharts, and Tailwind CSS. Vite runs the development server and builds the app. |

For an example that crosses the backend and frontend, the [Daily replay guide](nba-dashboard/ops/DAILY-CONTRACT.md) traces fictional box scores through SQLite and into React. With one advanced stat row missing, the reader still shows three verified scores and explains why it withheld the headline.
