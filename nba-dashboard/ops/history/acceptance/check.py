"""check.py DIR   Compares each edition in DIR with a separate recomputation from the archive and writes report.csv."""

import csv
import datetime as dt
import gzip
import hashlib
import json
import os
import re
import sys
import unicodedata

from kinds import *

allG = pd.read_pickle("G.pkl")
allday = allG.groupby("played_on").size()
MS = [
    (80, 0, 0, 0),
    (70, 0, 0, 0),
    (60, 0, 0, 0),
    (50, 10, 10, 0),
    (40, 10, 10, 0),
    (40, 20, 0, 0),
    (40, 15, 0, 0),
    (40, 0, 15, 0),
    (30, 20, 0, 0),
    (30, 0, 20, 0),
    (50, 0, 0, 0),
    (40, 0, 0, 1),
]
hit = lambda m, x: x.points >= m[0] and (x.rebounds or 0) >= m[1] and (x.assists or 0) >= m[2]
big = defaultdict(list)
for r in L[L.points >= 30][["game_id", "player_id", "player_name", "team_id", "points", "rebounds", "assists", "day"]].itertuples(index=False):
    big[r.day].append(r)
bigdays = sorted(big)


def last(day, game, player):
    f = next(x for x in bygame[game] if x.player_id == player)
    f = next((x for x in big[day] if x.game_id == game and x.player_id == player), None)
    if f is None:
        return None
    m = next((m for m in MS if hit(m, f)), None)
    if not m:
        return None
    ok = lambda x: hit(m, x) and (not m[3] or x.team_id == f.team_id)
    for d in reversed([d for d in bigdays if "1996-10-01" < d < day]):
        w = [x for x in big[d] if ok(x)]
        if w:
            return d, w
    return "never", []


def otd(ed):
    c = [x for d in bigdays if d[5:] == ed[5:] and "1996-10-01" < d < ed for x in big[d] if x.points >= 40]
    return sorted(c, key=lambda x: (-x.points, -int(x.day[:4]), x.player_id))


norm = lambda s: re.sub(r"[^a-z]", "", unicodedata.normalize("NFKD", s).encode("ascii", "ignore").decode().lower())
longday = lambda d: (lambda x: f"{x:%B} {x.day}, {x.year}")(dt.date.fromisoformat(d))
BAD = re.compile(r"\b(best ever|ever|history|historic|all[- ]time|record|greatest|youngest|oldest|rookie|unprecedented|most)\b", re.I)


MOST = re.compile(r"It was the most [a-z ]+ by anyone in a regular-season game this season\.")  # kinds.py decides when this is true
SCORING = {"career", "season", "scoring", "share", "slump", "streak", "finish", "report", "history"}


def claims(day, s, rules):
    """What is wrong with one story of the wider kinds, or nothing."""
    x = next((x for x in rules if (x["angle"], x["game"], x["player"], x["team"]) == (s["angle"], s["gameId"], s["playerId"], s["teamId"])), None)
    if x is None:
        return [f"the archive does not support: {s['headline']}"]
    said = s["article"]["summary"]
    wrong = [f"missing {w!r}: {s['headline']}" for w in x["head"] if w not in s["headline"]]
    wrong += [f"missing {w!r}: {said}" for w in x["deck"] if w not in said]
    if MOST.search(said) and not any(MOST.search(w) for w in x["deck"]):
        wrong.append("not the most this season: " + said)
    if int(x["score"]) != min(s["priority"], 99):
        wrong.append(f"scored {s['priority']}, archive says {x['score']}: {s['headline']}")
    if (s["figure"] or {}).get("value") != (None if x["figure"] is None else str(x["figure"])):
        wrong.append(f"figure {s['figure']} should be {x['figure']}: {s['headline']}")
    table = s["article"]["evidence"]
    if table["columns"][:3] == ["Player", "MIN", "PTS"]:
        for row in table["rows"]:
            y = next((y for y in bygame[s["gameId"]] if norm(y.player_name) == norm(row[0])), None)
            e = y and B[s["gameId"], y.player_id]
            want = y and [*line(y), int(e.steals), int(e.blocks), f"{int(e.fgm)}-{int(e.fga)}"]
            if want and want != row[2:8] or want and not row[8].startswith(f"{int(e.tpm)}-"):
                wrong.append(f"line {row} should be {want}")
    return wrong


def texts(s):
    return [s["headline"], s["deck"], *s["body"], s.get("lastTime") or ""]


def check(cat, ed, day, why, root):
    P = []
    N = []
    rd = lambda f: json.load(open(f"{root}/{ed}/{f}")) if os.path.exists(f"{root}/{ed}/{f}") else None
    pub, draft = rd("a.pub.json"), rd("a.json")
    raw = lambda f: open(f"{root}/{ed}/{f}", "rb").read() if os.path.exists(f"{root}/{ed}/{f}") else None
    if raw("a.pub.json") != raw("b.pub.json"):
        P.append("rerun without later data differs")
    arch = byday[day]
    exp = expected(day) if arch else []
    info = dict(
        status=pub["status"] if pub else "not published",
        schedule=pub["schedule"] if pub else "",
        lead="",
        n=0,
        ev="",
        reason=(pub or {}).get("reason") or ((draft or {}).get("list") or {}).get("blocker") or "",
    )
    if not pub:
        return info, P, N, exp
    complete = pub["status"] == "complete"
    st = pub["stories"]
    ts = (pub.get("teamStories") or []) + (pub.get("readingRoom") or [])
    h = pub.get("onThisDay")
    info.update(
        lead=st[0]["headline"] if st else "",
        n=len(st),
        ev=hashlib.sha256(json.dumps([s["evidence"] for s in st]).encode()).hexdigest()[:12] if st else "",
    )
    for s in st + ts + ([h] if h else []):
        for t in texts(s):
            if BAD.search(MOST.sub("", t)):
                P.append("superlative: " + t)
        if any(m in t for t in texts(s) for m in ["NaN", "null", "  ", "undefined"]):
            P.append("broken text")
    sc = {frozenset([int(g.home_score), int(g.away_score)]) for g in arch}
    for f in pub["finals"]:
        a, b = [int(x.split()[-1]) for x in f.split(" · ")]
        if frozenset([a, b]) not in sc:
            P.append(f"final not in archive: {f}")
    if complete and pub["schedule"] == "played" and len(pub["finals"]) != len(arch):
        (P if all(g.ready for g in arch) or len(pub["finals"]) > len(allG[allG.played_on == day]) else N).append(
            f"{len(pub['finals'])} finals, archive has {len(arch)}"
        )
    if not complete and (st or ts):
        P.append("limited edition carries stories")
    for s in st + ts:
        g = games.get(s["gameId"])
        if g is None or g.played_on != day:
            P.append("wrong game date " + s["id"])
            continue
        if (s["game"]["homeScore"], s["game"]["visitorScore"]) != (int(g.home_score), int(g.away_score)) or (
            s["game"]["homeTeamId"],
            s["game"]["visitorTeamId"],
        ) != (g.home_id, g.away_id):
            P.append("score " + s["id"])
        if s["playerId"]:
            me = [x for x in byplayer[s["playerId"]] if x.day <= day]
            x = next((x for x in me if x.game_id == s["gameId"]), None)
            if x is None:
                P.append("player not in archive box " + s["headline"])
                continue
            own = int(g.home_score if x.team_id == g.home_id else g.away_score)
            if (
                (s["id"].split("-")[4] in SCORING and int(x.points) != int(s["figure"]["value"]))
                or x.team_id != s["teamId"]
                or (s["split"] or s["id"].split("-")[4] in SCORING) and [v["value"] for v in s["split"]] != [int(x.points), own - int(x.points)]
            ):
                P.append("points " + s["headline"])
            a, b = norm(x.player_name), norm(s["playerName"])
            if a != b:
                N.append(f"name {x.player_name} / {s['playerName']}")
            if s["art"]:
                car = s["id"].split("-")[4] == "career"
                seq = [int(y.points) for y in me if car or season(y.game_id) == season(s["gameId"])]
                if seq != s["art"]["scores"]:
                    P.append(f"scores array differs from archive ({len(seq)} vs {len(s['art']['scores'])}): " + s["headline"])
            lt = s.get("lastTime")
            if lt:
                w = last(day, s["gameId"], s["playerId"])
                if not w:
                    P.append("unexpected last time " + lt)
                elif w[0] == "never":
                    if "1996-97" not in lt:
                        P.append("last time " + lt)
                elif longday(w[0]) not in lt or (len(w[1]) < 3 and not all(str(int(y.points)) in lt for y in w[1])):
                    P.append(f"last time: archive says {w[0]} {[(y.player_name, y.points) for y in w[1]]}; printed {lt}")
                else:
                    info["last"] = info.get("last", 0) + 1
            elif last(day, s["gameId"], s["playerId"]):
                info["lastheld"] = info.get("lastheld", 0) + 1
    for s in ts:
        if "-report-" in s["id"] and s["playerId"]:
            t = sorted([int(x.points) for x in bygame[s["gameId"]] if x.team_id == s["teamId"]])
            if t[-1] != int(s["figure"]["value"]) or t[-2] == t[-1]:
                P.append("not the top scorer " + s["headline"])
    if complete and pub["schedule"] == "played":
        cov = {s["teamId"] for s in st + ts if s["teamId"]}
        want = {t for g in arch for t in (g.home_id, g.away_id)}
        if cov != want:
            P.append(f"teams without a story {want - cov}")
    if complete and pub["schedule"] == "played":
        printed = draft["list"]["stories"]
        got = [(s["gameId"], s["playerId"] or s["angle"], s["angle"]) for s in printed]
        tries = []
        for proven in (True, False):
            ranked, every = ranking(day, proven)
            wider = [s for s in printed + draft["list"]["teams"] if s["angle"] not in SCORING | {"season-high", "career-high"}]
            wrong = [w for s in wider for w in claims(day, s, every)]
            want = [(x["game"], x["player"] or x["angle"], x["angle"]) for x in front(ranked)]
            tries.append((len(wrong), got != want, wrong, want, ranked, len(wider), proven))
        _, _, wrong, want, ranked, n, proven = min(tries, key=lambda t: t[:2])
        P += wrong
        info["wider"] = n
        info["league"] = int(proven)
        exp = front(ranked)
        if got != want:
            known = {(x["game"], x["player"] or x["angle"], x["angle"]) for x in ranked}
            (P if [x for x in got if x not in known] else N).append(f"ranking: paper {got} archive {[(w, float(x['score'])) for w, x in zip(want, exp)]}")
        else:
            info["ranked"] = len(want)
    if h:
        o = otd(ed)
        i = next(
            (i for i, x in enumerate(o) if x.game_id == h["gameId"] and x.player_id == h["playerId"] and int(x.points) == int(h["figure"]["value"])),
            None,
        )
        if i is None:
            P.append("on this day not in archive: " + h["headline"])
        elif i:
            N.append(f"on this day: archive has a bigger one, {o[0].player_name} {int(o[0].points)} on {o[0].day}")
    elif otd(ed):
        N.append(f"on this day withheld: {otd(ed)[0].player_name} {int(otd(ed)[0].points)}")
    return info, P, N, exp


FIELDS = [
    "category", "edition", "provider_date", "why_chosen", "competition", "source", "provider_answers_sha256", "stored_rows_sha256",
    "known_at", "status", "schedule", "expected_lead", "printed_lead", "stories", "evidence_sha256", "reader_reason", "result", "notes",
]  # fmt: skip
KINDS = {"001": "preseason", "002": "regular season", "003": "All-Star", "004": "playoffs", "005": "play-in", "006": "NBA Cup final"}
ZEROED = "49 games from March 7 to April 12, 2026 are stored as 0-0, so the desk cannot prove a career high and prints a season high"
# Checked one by one against the NBA season logs. Anything not listed here fails the run.
EXPLAINED = {
    ("2020-03-12", "scores array"): "The archive has no line for one scoreless appearance that the NBA log counts",
    ("2026-11-09", "ranking"): ZEROED,
    ("2026-12-05", "ranking"): ZEROED,
}


def early(edition, day, why):
    """Nights before the live tables, read from the private archive. They must match it or print nothing."""
    night = nights[day]
    paper = papers[edition]
    wrong = [s["headline"] for s in paper["stories"] if s["playerId"] and not any(
        r.player_id == s["playerId"] and int(r.points) == int(s["figure"]["value"]) for r in bygame[s["gameId"]])]  # fmt: skip
    if paper["status"] != "complete" and (paper["stories"] or paper["finals"]):
        wrong.append("a limited edition carries claims")
    sha = hashlib.sha256(json.dumps(night, sort_keys=True).encode()).hexdigest()
    lead = paper["stories"][0]["headline"] if paper["stories"] else ""
    return [paper["status"], paper["schedule"], "", lead, len(paper["stories"]), "", paper["reason"]], wrong, sha


if __name__ == "__main__":
    root = sys.argv[1]
    nights = {n["day"]: n for n in map(json.loads, open("nights.jsonl"))}
    papers = {p["edition"]: p for p in map(json.loads, gzip.open("early.jsonl.gz", "rt"))}
    inputs = {r[0]: r for r in csv.reader(open("inputs.csv"))}
    out = csv.writer(open("report.csv", "w"), lineterminator="\n")
    out.writerow(FIELDS)
    total = defaultdict(int)
    for category, edition, day, why in csv.reader(open("dates.csv")):
        kinds = "; ".join(sorted({KINDS[k] for k in allG[allG.played_on == day].competition})) or "no games in the archive"
        if category == "early":
            result, problems, stored = early(edition, day, why)
            notes, answers, source = [], "", "Moore v570 and Walsh v238"
        else:
            info, problems, notes, expect = check(category, edition, day, why, root)
            lead = expect[0] if expect else None
            who = lead and next((r.player_name for r in bygame[lead["game"]] if r.player_id == lead["player"]), lead["team"])
            said = f"{who} ({lead['angle']})" if lead else "no lead"
            result = [info["status"], info["schedule"], said, info["lead"], info["n"], info["ev"], info["reason"]]
            _, _, answers, _, stored = inputs[edition]
            source = "recorded NBA answers and stored box scores"
            for field in ("last", "lastheld", "wider", "league", "ranked"):
                total[field] += info.get(field, 0)
        for start, reason in ((s, r) for (e, s), r in EXPLAINED.items() if e == edition):
            kept = [p for p in problems if not p.startswith(start)]
            notes += [f"{p[:60]}: {reason}" for p in problems if p.startswith(start)]
            problems = kept
        total[result[0]] += 1
        total["failed"] += bool(problems)
        known = "unknown, collected January 2027"
        out.writerow([category, edition, day, why, kinds, source, answers, stored, known, *result, "FAIL" if problems else "pass",
                      " | ".join([*problems, *notes])[:600]])  # fmt: skip
        for line in problems:
            print(edition, "!!", line[:600])
    print(dict(total))
    sys.exit(total["failed"] > 0)
