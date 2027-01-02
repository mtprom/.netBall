-- Nothing after the night exists yet, and nobody knows who will be traded.
SET jit=off;
DELETE FROM "PlayerGameAdvanced" a USING "Games" g WHERE g."Id"=a."GameId" AND g."Date">:'d'::date;
DELETE FROM "PlayerGameStats" a USING "Games" g WHERE g."Id"=a."GameId" AND g."Date">:'d'::date;
DELETE FROM "Games" WHERE "Date">:'d'::date;
DELETE FROM "StandingsSnapshots"; DELETE FROM "PlayerSeasonStats"; DELETE FROM "PlayerHeat"; DELETE FROM "CachedScoreboards";
UPDATE "Players" SET "TeamId"=(SELECT min("Id") FROM "Teams" WHERE "Id">1610612000) WHERE "TeamId" IS NOT NULL;
