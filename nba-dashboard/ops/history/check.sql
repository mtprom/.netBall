DO $$
BEGIN
 IF (SELECT count(*) FROM history_v570.games) <> 73691
    OR (SELECT count(*) FROM history_v570.lines) <> 1682121
    OR (SELECT count(*) FROM history_v570.raw_player_extra) <> 848453
    OR EXISTS (SELECT FROM history_v570.raw_player_extra e WHERE NOT EXISTS
        (SELECT FROM history_v570.lines l WHERE l.extra_ref=e.ref))
    OR EXISTS (SELECT FROM history_v570.raw_team_extra e WHERE NOT EXISTS
        (SELECT FROM history_v570.team_boxes b WHERE b.extra_ref=e.ref))
    OR (SELECT count(*) FROM history_v570.sources) <> 10
    OR (SELECT count(*) FROM history_v570.ready_games WHERE season=2023 AND competition='002') < 1100
    OR EXISTS (SELECT FROM history_v570.appearances WHERE points IS NULL OR team_id<=0 OR player_id<=0)
 THEN RAISE EXCEPTION 'Archive inventory or validation failed'; END IF;
END $$;
SELECT competition, count(*), count(*) FILTER (WHERE ready) AS usable FROM history_v570.inventory GROUP BY 1 ORDER BY 1;
