-- Source record numbers count the header as row 1. Keep every original field.
SET LOCAL work_mem = '64MB';
SET LOCAL jit = off;
CREATE TABLE games AS
SELECT ref, lpad(gameid,10,'0') AS game_id, left(lpad(gameid,10,'0'),3) AS competition,
       CASE WHEN substring(lpad(gameid,10,'0'),4,2)::int >= 46 THEN 1900 ELSE 2000 END
       + substring(lpad(gameid,10,'0'),4,2)::int AS season,
       gamedatetimeest::date AS played_on, hometeamid::int AS home_id, awayteamid::int AS away_id,
       homescore::int AS home_score, awayscore::int AS away_score,
       hometeamname AS home_name, awayteamname AS away_name
FROM raw_games;
ALTER TABLE games ADD PRIMARY KEY(game_id);
CREATE INDEX ON games(played_on);
CREATE UNIQUE INDEX ON raw_bios(personid);
CREATE UNIQUE INDEX ON raw_player_extra(gameid,personid);
CREATE UNIQUE INDEX ON raw_team_extra(gameid,teamid);
CREATE UNIQUE INDEX ON raw_teams(gameid,teamid);
CREATE UNIQUE INDEX ON raw_players(gameid,personid);
CREATE INDEX ON raw_walsh(game_id);
ANALYZE games; ANALYZE raw_players; ANALYZE raw_player_extra;

-- Some orphan preseason rows use a clock instead of decimal minutes.
CREATE FUNCTION decimal_minutes(value text) RETURNS numeric LANGUAGE sql IMMUTABLE STRICT AS $$
 SELECT CASE WHEN value ~ '^[0-9]+:[0-5][0-9]$'
   THEN split_part(value,':',1)::numeric + split_part(value,':',2)::numeric/60
   WHEN position(':' in value)=0 THEN nullif(value,'')::numeric END
$$;

CREATE TABLE lines AS
WITH matched AS (
 SELECT p.*, g.season, g.played_on, e.ref AS extra_ref, b.ref AS bio_ref,
        CASE p.home WHEN '1' THEN g.home_id WHEN '0' THEN g.away_id END AS expected_team,
        CASE p.home WHEN '1' THEN g.away_id WHEN '0' THEN g.home_id END AS expected_other,
        CASE p.home WHEN '1' THEN g.home_name WHEN '0' THEN g.away_name END AS expected_name,
        (e.ref IS NOT NULL AND (e.points::numeric IS DISTINCT FROM p.points::numeric
          OR e.home IS DISTINCT FROM p.home OR e.gamedatetimeest IS DISTINCT FROM p.gamedatetimeest
          OR decimal_minutes(e.numminutes) IS DISTINCT FROM decimal_minutes(p.numminutes)
          OR e.opponentteamid IS NOT NULL AND e.opponentteamid <> p.opponentteamid)) AS disagreement,
        greatest(decimal_minutes(p.numminutes),p.points::numeric,p.fieldgoalsattempted::numeric,
          p.foulspersonal::numeric,p.reboundstotal::numeric,p.assists::numeric,p.blocks::numeric,
          p.steals::numeric,p.turnovers::numeric,e.possessions::numeric,e.pace::numeric)>0 AS active,
        e.netrating::numeric AS rating, e.playerteamid::int AS extra_team
 FROM raw_players p LEFT JOIN games g ON g.game_id=lpad(p.gameid,10,'0')
 LEFT JOIN raw_player_extra e USING(gameid,personid)
 LEFT JOIN raw_bios b USING(personid)
)
SELECT ref, extra_ref, bio_ref, lpad(gameid,10,'0') AS game_id, personid::int AS player_id,
       concat_ws(' ',firstname,lastname) AS player_name,
       coalesce(playerteamid::int,expected_team) AS team_id, playerteamid IS NULL AS inferred_team,
       CASE WHEN nullif(comment,'') IS NOT NULL THEN
          CASE WHEN comment ~ '^(DNP|DND|NWT)' AND NOT coalesce(active,false) AND extra_ref IS NULL
               THEN 'dnp' ELSE 'conflict' END
          WHEN active THEN 'played' ELSE 'unknown' END AS participation,
       CASE WHEN played_on IS NULL THEN 'orphan'
            WHEN personid IS NULL OR personid::int <= 0 OR bio_ref IS NULL THEN 'identity'
            WHEN gamedatetimeest::date IS DISTINCT FROM played_on THEN 'date'
            WHEN expected_team IS NULL OR expected_team<=0 OR playerteamname IS DISTINCT FROM expected_name
              OR playerteamid::int <> expected_team OR opponentteamid::int <> expected_other
              OR extra_team <> expected_team THEN 'team'
            WHEN numminutes IS NOT NULL AND decimal_minutes(numminutes) IS NULL THEN 'invalid minutes'
            WHEN disagreement THEN 'advanced conflict'
            WHEN points::numeric::int<0 OR (active AND points IS NULL) THEN 'points' END AS issue,
       points::numeric::int AS points, CASE WHEN decimal_minutes(numminutes)>0 THEN decimal_minutes(numminutes) END AS minutes,
       CASE WHEN season>=1996 THEN rating END AS net_rating,
       CASE WHEN season>=1996 THEN assists::numeric::int END AS assists,
       CASE WHEN season>=1996 THEN reboundstotal::numeric::int END AS rebounds,
       CASE WHEN season>=1996 THEN steals::numeric::int END AS steals,
       CASE WHEN season>=1996 THEN blocks::numeric::int END AS blocks
FROM matched;
CREATE UNIQUE INDEX ON lines(game_id,player_id);
CREATE INDEX ON lines(player_id,game_id);
ANALYZE lines;

CREATE TABLE team_boxes AS
SELECT t.ref, e.ref AS extra_ref, g.game_id, t.teamid::int AS team_id,
       t.teamscore::numeric::int AS points, t.home='1' AS is_home,
       (t.teamid::int>0 AND t.gamedatetimeest::date=g.played_on AND
         (CASE t.home WHEN '1' THEN (t.teamid::int,t.opponentteamid::int,t.teamscore::numeric::int,t.opponentscore::numeric::int)
            = (g.home_id,g.away_id,g.home_score,g.away_score)
          WHEN '0' THEN (t.teamid::int,t.opponentteamid::int,t.teamscore::numeric::int,t.opponentscore::numeric::int)
            = (g.away_id,g.home_id,g.away_score,g.home_score) ELSE false END)
         AND (e.ref IS NULL OR (e.teamscore::numeric::int=t.teamscore::numeric::int AND e.home=t.home))) IS TRUE AS valid
FROM raw_teams t JOIN games g ON g.game_id=lpad(t.gameid,10,'0')
LEFT JOIN raw_team_extra e USING(gameid,teamid);
CREATE UNIQUE INDEX ON team_boxes(game_id,team_id);

CREATE TABLE quarantine AS
WITH totals AS (
 SELECT l.game_id, sum(points) FILTER(WHERE team_id=home_id AND participation='played') AS hp,
        sum(points) FILTER(WHERE team_id=away_id AND participation='played') AS ap,
        bool_or(issue IS NOT NULL) AS bad_line,
        bool_or(participation IN ('unknown','conflict')) AS uncertain
 FROM lines l JOIN games USING(game_id) GROUP BY l.game_id
), paired AS (
 SELECT game_id, count(*) FILTER(WHERE valid) AS good FROM team_boxes GROUP BY game_id
)
SELECT g.game_id, reason FROM games g LEFT JOIN totals USING(game_id) LEFT JOIN paired USING(game_id)
LEFT JOIN raw_walsh w USING(game_id)
CROSS JOIN LATERAL unnest(array[
 CASE WHEN competition NOT IN ('002','004') THEN 'other competition' END,
 CASE WHEN played_on NOT BETWEEN make_date(season,9,1) AND
   CASE WHEN season=2019 THEN date '2020-10-11' ELSE make_date(season+1,8,31) END THEN 'season' END,
 CASE WHEN home_id<=0 OR away_id<=0 OR home_id=away_id OR home_score<=0 OR away_score<=0
   OR home_score=away_score THEN 'invalid final' END,
 CASE WHEN good IS DISTINCT FROM 2 THEN 'team totals' END,
 CASE WHEN hp IS DISTINCT FROM home_score OR ap IS DISTINCT FROM away_score THEN 'player totals' END,
 CASE WHEN bad_line THEN 'player conflict' END,
 CASE WHEN uncertain THEN 'participation' END,
 CASE WHEN w.game_id IS NOT NULL AND (w.pts_home::numeric,w.pts_away::numeric,w.game_date::date,
   w.team_id_home::int,w.team_id_away::int) IS DISTINCT FROM
   (home_score,away_score,played_on,home_id,away_id) THEN 'Walsh conflict' END
]) reason WHERE reason IS NOT NULL
UNION SELECT DISTINCT game_id,'missing game' FROM lines WHERE issue='orphan'
UNION SELECT game_id,'Walsh only' FROM raw_walsh w WHERE left(game_id,3) IN ('002','004')
AND NOT EXISTS(SELECT FROM games g WHERE g.game_id=w.game_id);
CREATE UNIQUE INDEX ON quarantine(game_id,reason);
CREATE VIEW inventory AS SELECT g.*, NOT EXISTS(SELECT FROM quarantine q WHERE q.game_id=g.game_id) AS ready FROM games g;
CREATE VIEW ready_games AS SELECT * FROM inventory WHERE ready;
CREATE VIEW appearances AS
SELECT l.game_id,g.played_on,g.competition,g.season,l.player_id,l.player_name,l.team_id,l.inferred_team,
 l.points,l.minutes,l.assists,l.rebounds,l.steals,l.blocks,l.net_rating,l.ref,l.extra_ref
FROM lines l JOIN ready_games g USING(game_id) WHERE participation='played' AND issue IS NULL;
CREATE TABLE coverage AS
SELECT season,competition,played_on,count(DISTINCT game_id) AS games,count(*) AS appearances,
 count(points) AS points,count(minutes) AS minutes,count(assists) AS assists,count(rebounds) AS rebounds,
 count(steals) AS steals,count(blocks) AS blocks,count(net_rating) AS net_rating,false AS independently_verified
FROM appearances GROUP BY season,competition,played_on;
