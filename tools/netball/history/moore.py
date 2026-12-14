"""Local P1 acceptance only. Read pinned CSVs and keep all derived rows private."""
import csv
import hashlib
import json
import subprocess
import sys
import tempfile
from collections import Counter, defaultdict
from decimal import Decimal
from pathlib import Path

HERE = Path(__file__).resolve().parent
SOURCE = "eoinamoore/historical-nba-data-and-player-box-scores:v570"
# From the 2026-12-08 audit download manifest. Never fetch or accept a newer version.
SHA256 = {
    "Games.csv": "879e13094fa8148212aa02bd79b00ebfc51662163d115ef5a5824d91de0c6422",
    "PlayerStatistics.csv": "27428ef0968debdf60b67436149cefa0eb0bccdfba090f0fd245db2e5871e6d0",
    "TeamStatistics.csv": "3735b902be5b3c20264c9d893010b68efae2d17ee124f1ae12b1e7aeddeea1b2",
    "PlayerStatisticsExtended.csv": "b3608954b5503c132554c955863904aa5d77f0234aea39c9dbbeb8f451ef5bf7",
    "Players.csv": "e7d530faa10368a0c8fad6ab111a86f0adc6bfdecbda27945f802afe11bf3858",
    "TeamHistories.csv": "8e16158a963e6d66aef3cf053fee3c46d4c4e646c7c1c7446b865296ba188388",
}
# Observed regular-season ranges for these two extracts, not inferred season boundaries.
WINDOWS = {2023: ("2023-10-24", "2024-04-14"), 1946: ("1946-11-26", "1947-03-30")}


def check(condition, reason):
    if not condition:
        raise ValueError(reason)


def digest(path):
    with path.open("rb") as stream:
        sha = hashlib.sha256()
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(block)
        return sha.hexdigest()


def rows(root, name):
    path = root / name
    check(digest(path) == SHA256[name], f"Unexpected checksum for {name}")
    with path.open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.reader(stream)
        header = next(reader)
        index = header.index("gameId") if "gameId" in header else None
        for number, values in enumerate(reader, 2):
            if index is not None:
                key = values[index]
                if len(key) != 8 or key[:3] not in ("223", "246"):
                    continue
            check(len(values) == len(header), f"Invalid record in {name} at {number}")
            yield dict(zip(header, values), ref=f"{name}#{number}")


def require_unique(records, *columns):
    result = {}
    for row in records:
        key = tuple(row[column] for column in columns)
        check(key not in result, f"Duplicate {columns} key {key}")
        result[key] = row
    return result


def participation(row, extended):
    activity = any(Decimal(row[k] or 0) > 0 for k in
                   ("numMinutes", "points", "fieldGoalsAttempted", "foulsPersonal"))
    if row["comment"]:
        if activity or extended or not row["comment"].startswith(("DNP", "DND", "NWT")):
            return "conflict"
        return "dnp"
    if activity or (extended and any(Decimal(extended[k] or 0) > 0 for k in ("possessions", "pace"))):
        return "played"
    return "unknown"


def field(raw, available=True):
    if not available:
        return {"state": "Unrecorded"}
    if not raw:
        return {"state": "Unknown"}
    value = Decimal(raw)
    return {"state": "Recorded", "value": int(value) if value == int(value) else float(value)}


def group(records):
    grouped = defaultdict(list)
    for row in records:
        grouped[row["gameId"]].append(row)
    return grouped


def load(root):
    games = require_unique(rows(root, "Games.csv"), "gameId")
    teams = require_unique(rows(root, "TeamStatistics.csv"), "gameId", "teamId")
    players = require_unique(rows(root, "PlayerStatistics.csv"), "gameId", "personId")
    advanced = require_unique(rows(root, "PlayerStatisticsExtended.csv"), "gameId", "personId")
    bios = require_unique(rows(root, "Players.csv"), "personId")
    histories = list(rows(root, "TeamHistories.csv"))
    check(advanced.keys() <= players.keys(), "Unmatched extended player")
    game_ids = {key[0] for key in games}
    check(game_ids == {k[0] for k in teams} == {k[0] for k in players}, "Unmatched game")
    return games.values(), group(teams.values()), group(players.values()), group(advanced.values()), bios, histories


def stage_game(game, teams, players, advanced, bios, histories, scope):
    year = scope["seasonStartYear"]
    modern = year == 2023
    key = game["gameId"]
    box = {r["personId"]: r for r in advanced[key]}
    date = game["gameDateTimeEst"][:10]
    start, end = WINDOWS[year]
    check(start <= date <= end and game["gameType"] in ("Regular Season", "NBA Emirates Cup"), key)
    check(len(teams) == 2 and {t["home"] for t in teams} == {"1", "0"}, key)
    sides = {}
    issues = []
    refs = [game["ref"]]
    for team in teams:
        side, other = ("home", "away") if team["home"] == "1" else ("away", "home")
        team_id = team["teamId"]
        refs.append(team["ref"])
        check(team_id == game[side + "teamId"] and team["opponentTeamId"] == game[other + "teamId"]
              and team["gameDateTimeEst"] == game["gameDateTimeEst"]
              and team["teamScore"] == game[side + "Score"] and team["opponentScore"] == game[other + "Score"]
              and team["gameType"] == "Regular Season", team["ref"])
        matches = [h for h in histories if h["teamId"] == team_id and
                   h["league"] == ("NBA" if modern else "BAA") and
                   int(h["seasonFounded"]) <= year <= int(h["seasonActiveTill"]) and
                   h["teamName"] == team["teamName"] == game[side + "teamName"] and
                   h["teamCity"] == team["teamCity"] == game[side + "teamCity"]]
        check(len(matches) == 1, f"Unresolved franchise {team['ref']}")
        refs.append(matches[0]["ref"])
        expected = sorted(int(r["personId"]) for r in box.values() if r["playerteamId"] == team_id)
        sides[side] = dict(teamId=int(team_id), points=int(team["teamScore"]), expectedPlayingPlayerIds=expected)
        total = sum(Decimal(r["points"]) for r in players if r["playerteamId"] == team_id)
        if total != int(team["teamScore"]):
            issues.append(dict(reason="ScoreConflict", team=team["ref"], official=int(team["teamScore"]),
                               playerSum=str(total)))

    appearances = []
    for player in players:
        pid = player["personId"]
        team_id = int(player["playerteamId"])
        side, other = ("home", "away") if player["home"] == "1" else ("away", "home")
        ext = box.get(pid)
        check(player["home"] in ("0", "1") and team_id == sides[side]["teamId"] and
              int(player["opponentteamId"]) == sides[other]["teamId"] and
              player["gameDateTimeEst"] == game["gameDateTimeEst"] and
              player["gameType"] == game["gameType"], player["ref"])
        bio = bios[(pid,)]
        refs.extend([player["ref"], bio["ref"]])
        # DNPs have no extended line. Two display variants recur under the same
        # unique biography key on active and inactive rows in this frozen season.
        names = (player["firstName"], player["lastName"], bio["firstName"], bio["lastName"])
        check(names[:2] == names[2:] or (modern and names == {
            "1629048": ("ga", "Bitadze", "Goga", "Bitadze"),
            "202710": ("Jimmy", "Butler", "Jimmy", "Butler III")
        }.get(pid)), f"Identity conflict {player['ref']}")
        if ext:
            refs.append(ext["ref"])
            check(all(ext[k] == player[k] for k in ("gameDateTimeEst", "home", "playerteamId",
                  "opponentteamId", "points", "numMinutes", "firstName", "lastName")), ext["ref"])

        status = participation(player, ext)
        if status in ("unknown", "conflict") or (modern and status == "played" and not ext):
            issues.append(dict(reason="ParticipationUnresolved", row=player["ref"]))
            continue
        line = None
        if status == "played":
            line = dict(points=field(player["points"]), minutes=field(player["numMinutes"], modern),
                        netRating=field(ext["netRating"] if ext else "", modern))
        appearances.append(dict(sourceRow=player["ref"] + ("+" + ext["ref"] if ext else ""),
                                league="BaaNba", rawGameId=key, teamId=team_id, playerId=int(pid), played=line))
    if issues:
        return None, [], dict(gameId=key.zfill(10), issues=issues, originalRows=refs)
    return dict(sourceRow="+".join(refs[:5]), rawGameId=key, scope=scope, providerDate=date,
                sourceRosterOnly=not modern, **sides), appearances, None


def prepare(year, data):
    games, teams, players, advanced, bios, histories = data
    selected = [g for g in games if g["gameId"].startswith(f"2{year % 100:02}")]
    check(len(selected) == (1230 if year == 2023 else 18), "Game catalog count changed")
    if year == 2023:
        totals = [sum(int(t[k]) for g in selected for t in teams[g["gameId"]])
                  for k in ("fieldGoalsMade", "fieldGoalsAttempted", "teamScore")]
        check(totals == [103739, 218702, 280960], "Season controls disagree")
    scope = dict(league="BaaNba", competition="RegularSeason", seasonStartYear=year)
    start, end = WINDOWS[year]
    # Inventory all supplied games before quarantining any. The modern roster
    # comes from the extended file. The early list only counts demonstrable activity.
    inventory = dict(sourceVersion=SOURCE + "/inventory", sourceInventoryOnly=True,
                     games=[], playingAppearances=[])
    interval = dict(firstDate=start, lastDate=end)
    snapshot = dict(schemaVersion=1, sourceVersion=SOURCE, games=[], appearances=[],
                    windows=[dict(seasonStartYear=year, dates=interval)], identityDecisions=[],
                    coverage=[dict(season=scope, interval=interval, expectations=inventory)])
    rejected = []
    for game in selected:
        key = game["gameId"]
        inventory["games"].append(dict(canonicalGameId=key.zfill(10), date=teams[key][0]["gameDateTimeEst"][:10]))
        for row in (advanced[key] if year == 2023 else players[key]):
            if year == 1946 and participation(row, None) != "played":
                continue
            inventory["playingAppearances"].append(dict(canonicalGameId=key.zfill(10),
                teamId=int(row["playerteamId"]), playerId=int(row["personId"])))
        entry, lines, rejection = stage_game(game, teams[key], players[key], advanced, bios, histories, scope)
        if rejection:
            rejected.append(rejection)
        else:
            snapshot["games"].append(entry)
            snapshot["appearances"].extend(lines)
    return snapshot, rejected


def write(path, obj):
    with path.open("x", encoding="utf-8") as stream:
        json.dump(obj, stream, separators=(",", ":"), sort_keys=True, allow_nan=False)


def replay(root, output):
    data = load(root)
    result = {}
    for year in WINDOWS:
        snapshot, rejected = prepare(year, data)
        path = output / f"{year}.json"
        write(path, snapshot)
        write(output / f"{year}-quarantine.json", dict(source=SOURCE, sha256=SHA256, rejected=rejected))
        report = output / f"{year}-report.json"
        subprocess.run(["dotnet", str(HERE / "bin/Debug/net8.0/History.dll"), str(path),
                        digest(path), str(report)], check=True)
        batch = json.loads(report.read_bytes())
        check(not batch["rejected"], "Unexpected downstream rejection")
        games = require_unique(batch["accepted"], "canonicalGameId")
        check(games and len(games) == len(snapshot["games"]), "No accepted games or lost rows")
        counts = Counter()
        keys = set()
        for (game_id,), game in games.items():
            for row in game["appearances"]:
                player = row["player"]
                key = (game_id, player["playerId"])
                check(key not in keys, f"Repeated player key {key}")
                keys.add(key)
                appearance = player["appearance"]
                counts[appearance["$type"]] += 1
                if appearance["$type"] == "played":
                    for name in ("points", "minutes", "netRating"):
                        item = appearance[name]
                        counts[name + item["state"]] += 1
                        if item["value"] == 0:
                            counts[name + "Zero"] += 1
        check(len(keys) == len(snapshot["appearances"]), "Appearance count changed")
        coverage = require_unique([dict(entry, field=entry["scope"]["field"]) for entry in batch["coverage"]], "field")
        check(set(coverage) == {("Points",), ("Minutes",), ("NetRating",)}, "Missing field evidence")
        for (name,), entry in coverage.items():
            check(entry["sourceInventoryOnly"] and entry["continuousVerifiedStart"] is None,
                  "Source inventory cannot verify an interval")
            check({g["canonicalGameId"] for g in entry["missingGames"]} == {g["gameId"] for g in rejected}
                  and not entry["unexpectedGames"] and not entry["unexpectedAppearances"]
                  and not entry["invalidValues"], "Unexplained inventory difference")
            for state, number in entry["values"].items():
                check(number == counts[name[0].lower() + name[1:] + state.capitalize()], "Field count differs")
        points = coverage[("Points",)]
        check(points["expectedAppearances"] == (26401 if year == 2023 else 305), "Appearance inventory changed")
        check(points["expectedAppearances"] == counts["played"] + len(points["missingAppearances"]),
              "Missing playing keys")
        result[year] = dict(accepted=len(games), rows=len(keys), states=dict(counts),
                            quarantined=len(rejected), continuousVerifiedStart=points["continuousVerifiedStart"],
                            catalogShortfall=(1230 if year == 2023 else 331) - points["expectedGames"],
                            missingInventoryKeys=len(points["missingAppearances"]),
                            issues=dict(Counter(i["reason"] for g in rejected for i in g["issues"])))
    return result


def main(root):
    # Independently rebuild both snapshots. Never ship the resulting evidence.
    parent = Path(tempfile.mkdtemp(prefix="moore-p1-"))
    print(f"Private local reports in {parent}", flush=True)
    runs = []
    for run in ("first", "second"):
        output = parent / run
        output.mkdir()
        result = replay(root, output)
        runs.append((result, {p.name: digest(p) for p in sorted(output.iterdir())}))
    check(runs[0] == runs[1], "Replay differs")
    print(json.dumps(dict(seasons=result, sha256=runs[0][1]), indent=2))


if __name__ == "__main__":
    main(Path(sys.argv[1]))
