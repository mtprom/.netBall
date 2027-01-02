-- psql -XqAt -v first=2023-10-24 -v last=2024-04-14 -f slates.sql
-- Each line is one provider date. Missing or disputed slates remain visible.
BEGIN READ ONLY;
SET LOCAL search_path = history_v570, pg_catalog;
SET LOCAL jit = off;
WITH days AS (
 SELECT generate_series(:'first'::date, :'last'::date, interval '1 day')::date AS day
), catalog AS MATERIALIZED (
 SELECT g.*, h.teamcity AS hc, a.teamcity AS ac, trim(h.teamabbrev) AS ha, trim(a.teamabbrev) AS aa
 FROM inventory g
 LEFT JOIN raw_franchises h ON h.teamid=g.home_id::text AND g.season BETWEEN h.seasonfounded::int AND h.seasonactivetill::int AND h.league='NBA' AND h.teamname=g.home_name
 LEFT JOIN raw_franchises a ON a.teamid=g.away_id::text AND g.season BETWEEN a.seasonfounded::int AND a.seasonactivetill::int AND a.league='NBA' AND a.teamname=g.away_name
 WHERE played_on BETWEEN :'first' AND :'last'
), boxes AS (
 SELECT c.game_id, json_agg(json_build_object('playerId',l.player_id,'name',l.player_name,
    'teamId',l.team_id,'points',l.points,'minutes',l.minutes,'advanced',l.extra_ref IS NOT NULL)
    ORDER BY l.player_id) AS players
 FROM catalog c JOIN lines l USING(game_id) WHERE l.participation='played' AND c.ready AND c.season>=2015
 GROUP BY c.game_id
), expected AS (
 SELECT game_date::date AS day, array_agg(game_id ORDER BY game_id) AS ids
 FROM raw_walsh WHERE game_date::date BETWEEN :'first' AND :'last' AND left(game_id,3)='002' GROUP BY 1
)
SELECT json_build_object('day',day,'confirmed',coalesce(ids=array_agg(c.game_id ORDER BY c.game_id),false),
 'games',coalesce(json_agg(json_build_object('id',c.game_id,'ready',c.ready,'homeId',home_id,'awayId',away_id,
 'home',home_score,'away',away_score,'homeName',home_name,'awayName',away_name,
 'homeCity',hc,'awayCity',ac,'homeCode',ha,'awayCode',aa,'players',players)
 ORDER BY c.game_id) FILTER(WHERE c.game_id IS NOT NULL),'[]'))
FROM days LEFT JOIN expected USING(day) LEFT JOIN catalog c ON c.played_on=day LEFT JOIN boxes USING(game_id)
GROUP BY day,ids ORDER BY day;
COMMIT;
