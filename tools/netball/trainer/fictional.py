"""Generate a fresh synthetic rehearsal, never an owner batch."""
import hashlib
import json
from pathlib import Path
import sys


def generate(directory):
    directory.mkdir(mode=0o700)
    season = dict(league="BaaNba", competition="RegularSeason", seasonStartYear=2023)
    interval = dict(firstDate="2023-12-01", lastDate="2023-12-09")
    expected = dict(sourceVersion="fictional-schedule:v1", games=[], playingAppearances=[],
                    sourceInventoryOnly=False)
    snapshot = dict(schemaVersion=1, sourceVersion="fictional-trainer:v1", games=[], appearances=[],
                    windows=[dict(seasonStartYear=2023, dates=interval)], identityDecisions=[],
                    coverage=[dict(season=season, interval=interval, expectations=expected)])
    names = {}
    for day in range(1, 10):
        date = f"2023-12-{day:02}"
        for court in range(4):
            game = f"00223{day * 10 + court:05}"
            expected["games"].append(dict(canonicalGameId=game, date=date))
            sides = []
            for player in (court * 2 + 1, court * 2 + 2):
                names[player] = f"Fictional Player {player}"
                points = 38 + player * 2 if day == 8 + court // 2 else 6 + player
                sides.append(dict(teamId=player, points=points, expectedPlayingPlayerIds=[player]))
                expected["playingAppearances"].append(dict(canonicalGameId=game, teamId=player, playerId=player))
                snapshot["appearances"].append(dict(
                    sourceRow=f"box/{game}/{player}", rawGameId=game, league="BaaNba",
                    playerId=player, teamId=player, played=dict(points=dict(state="Recorded", value=points),
                    minutes=dict(state="Unrecorded"), netRating=dict(state="Unrecorded"))))
            snapshot["games"].append(dict(sourceRow=f"game/{game}", rawGameId=game, scope=season,
                                          providerDate=date, home=sides[0], away=sides[1]))
    data = json.dumps(snapshot).encode()
    (directory / "snapshot.json").write_bytes(data)
    (directory / "names.json").write_text(json.dumps(names))
    print(hashlib.sha256(data).hexdigest())


if __name__ == "__main__":
    generate(Path(sys.argv[1]))
