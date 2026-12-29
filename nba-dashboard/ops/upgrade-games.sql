-- Fictional teams, players and games for ops/test-upgrade. Last season is complete, this one runs to yesterday.
BEGIN;
CREATE TEMP TABLE this AS SELECT (extract(year FROM now()) - (extract(month FROM now()) < 10)::int)::int AS season;

INSERT INTO "Seasons" ("Year", "CreatedAt") SELECT season - 1, now() FROM this UNION ALL SELECT season, now() FROM this;

-- Real rows often have no abbreviation.
INSERT INTO "Teams" ("Id", "Abbreviation", "City", "Conference", "Division", "FullName", "Name", "UpdatedAt")
SELECT t, CASE WHEN t % 3 = 0 THEN '' ELSE 'T' || t END, 'City ' || t, CASE WHEN t <= 15 THEN 'East' ELSE 'West' END,
  'Division ' || (t - 1) / 5, 'City ' || t || ' Testers', 'Testers', now()
FROM generate_series(1, 30) t;

INSERT INTO "Players" ("Id", "FirstName", "LastName", "Height", "Weight", "IsActive", "JerseyNumber", "Position", "TeamId", "UpdatedAt")
SELECT 1000 * t + p, CASE WHEN p = 1 THEN 'Rook' ELSE 'Player' || p END, 'O''Test-é' || t, '6-6', '200', true, '', 'G', t, now()
FROM generate_series(1, 30) t, generate_series(1, 10) p;

-- A round robin. All 30 teams play on each of 82 days.
INSERT INTO "Games" ("Id", "Arena", "Date", "HomeTeamId", "VisitorTeamId", "HomeScore", "VisitorScore", "IngestedAt", "Period", "Postseason", "SeasonId", "Status", "TimeRemaining")
SELECT '002' || right(s."Year"::text, 2) || lpad((day * 15 + i + 1)::text, 5, '0'), 'Test Arena',
  (make_date(s."Year", 10, 21) + day)::timestamp AT TIME ZONE 'UTC',
  CASE WHEN (day + i) % 2 = 0 THEN a ELSE b END, CASE WHEN (day + i) % 2 = 0 THEN b ELSE a END,
  home, CASE WHEN visitor = home THEN visitor + 1 ELSE visitor END,
  now(), CASE WHEN (day + i) % 17 = 0 THEN 5 ELSE 4 END, false, s."Id", 'Final', ''
FROM "Seasons" s, generate_series(0, 81) day, generate_series(0, 14) i,
  LATERAL (SELECT (day + i) % 29 + 1 AS a, CASE WHEN i = 0 THEN 30 ELSE (day - i + 29) % 29 + 1 END AS b) teams,
  LATERAL (SELECT 95 + (day * 7 + i * 5) % 30 AS home, 95 + (day * 11 + i * 3 + 1) % 30 AS visitor) scores
WHERE make_date(s."Year", 10, 21) + day < current_date;

-- A postponed game and a playoff game.
INSERT INTO "Games" ("Id", "Arena", "Date", "HomeTeamId", "VisitorTeamId", "HomeScore", "VisitorScore", "IngestedAt", "Period", "Postseason", "SeasonId", "Status", "TimeRemaining")
SELECT v.id, '', make_date(s."Year" + 1, v.month, 20)::timestamp AT TIME ZONE 'UTC', 1, 2, v.home, v.visitor, now(), v.period, v.playoff, s."Id", v.status, ''
FROM this JOIN "Seasons" s ON s."Year" = this.season - 1,
  (VALUES ('0029900001', 2, 0, 0, 0, false, 'Scheduled'), ('0049900001', 4, 101, 99, 4, true, 'Final')) v(id, month, home, visitor, period, playoff, status);

-- Ten players a team. The tenth never plays.
INSERT INTO "PlayerGameStats" ("GameId", "PlayerId", "TeamId", "Minutes", "Points", "FieldGoalsMade", "FieldGoalsAttempted", "FieldGoalPct", "ThreePointersMade", "ThreePointersAttempted", "ThreePointPct", "FreeThrowsMade", "FreeThrowsAttempted", "FreeThrowPct", "OffensiveRebounds", "DefensiveRebounds", "Rebounds", "Assists", "Steals", "Blocks", "Turnovers", "PersonalFouls", "PlusMinus", "StartPosition")
SELECT g."Id", p."Id", p."TeamId", played * (24.5 + n), played * (2 * fg + 1 + ft), played * fg, played * 2 * fg, played * 0.5,
  played, played * 3, played * 0.333, played * ft, played * ft, played, played, played * reb, played * (reb + 1), played * reb,
  played, 0, played * 2, played * 3, played * (g."HomeScore" - g."VisitorScore"), CASE WHEN n <= 5 THEN 'G' ELSE '' END
FROM "Games" g JOIN "Players" p ON p."TeamId" IN (g."HomeTeamId", g."VisitorTeamId"),
  LATERAL (SELECT p."Id" % 1000 AS n, (p."Id" % 1000 < 10)::int AS played, abs(hashtext(g."Id" || p."Id")::bigint) AS h) x,
  LATERAL (SELECT (1 + h % 9)::int AS fg, (h % 5)::int AS ft, (h % 7)::int AS reb) line
WHERE g."Status" = 'Final';

-- A few games have no advanced box score.
INSERT INTO "PlayerGameAdvanced" ("GameId", "PlayerId", "TeamId", "Minutes", "OffRating", "DefRating", "NetRating", "Pace", "Pie", "UsgPct", "TsPct", "EfgPct", "AstPct", "RebPct", "OrebPct", "DrebPct")
SELECT "GameId", "PlayerId", "TeamId", "Minutes", 112.5, 110.25, 2.25, 99.5, 0.1, 0.2, 0.55, 0.5, 0.15, 0.1, 0.05, 0.12
FROM "PlayerGameStats" WHERE right("GameId", 2) <> '07';

INSERT INTO "PlayerSeasonStats" ("PlayerId", "SeasonId", "TeamId", "GamesPlayed", "MinAvg", "PtsAvg", "RebAvg", "AstAvg", "StlAvg", "BlkAvg", "ToAvg", "FgPct", "Fg3Pct", "FtPct", "TsPct", "UsgPct", "NetRating", "Per", "Pie", "UpdatedAt")
SELECT s."PlayerId", g."SeasonId", s."TeamId", count(*), round(avg(s."Minutes"), 1), round(avg(s."Points"), 1), round(avg(s."Rebounds"), 1),
  round(avg(s."Assists"), 1), 1, 0, 2, 0.5, 0.333, 1, 0.55, 0.2, 2.25, 0, 0.1, now()
FROM "PlayerGameStats" s JOIN "Games" g ON g."Id" = s."GameId" WHERE s."Minutes" > 0 AND NOT g."Postseason" GROUP BY 1, 2, 3;

INSERT INTO "StandingsSnapshots" ("TeamId", "SeasonId", "SnapshotDate", "Wins", "Losses", "WinPct", "ConfRank", "DivRank", "HomeRecord", "AwayRecord", "Last10", "Streak", "OffRating", "DefRating", "NetRating", "Pace")
SELECT team, season, max(date) + interval '1 day', sum(won), count(*) - sum(won), round(sum(won)::numeric / count(*), 3),
  row_number() OVER (PARTITION BY season, team <= 15 ORDER BY sum(won) DESC, team), 1 + team % 5, '20-21', '21-20', '5-5', 'W1', 112.5, 110.25, 2.25, 99.5
FROM (SELECT "HomeTeamId" AS team, "SeasonId" AS season, "Date" AS date, ("HomeScore" > "VisitorScore")::int AS won FROM "Games" WHERE "Status" = 'Final' AND NOT "Postseason"
  UNION ALL SELECT "VisitorTeamId", "SeasonId", "Date", ("VisitorScore" > "HomeScore")::int FROM "Games" WHERE "Status" = 'Final' AND NOT "Postseason") results
GROUP BY team, season;

INSERT INTO "SyncStates" ("Key", "Value", "UpdatedAt")
SELECT 'backfill_season_' || (season - 1), 'complete', now() FROM this UNION ALL SELECT 'season_avg_' || (season - 1), 'complete', now() FROM this;
COMMIT;
