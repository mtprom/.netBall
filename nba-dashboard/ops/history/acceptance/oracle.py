"""Independent recomputation from the private Moore/Walsh archive. Shares no code or data with the worker."""

import statistics as st
from collections import defaultdict
from decimal import Decimal as D
from decimal import getcontext

import pandas as pd

getcontext().prec = 28
L = pd.read_pickle("L.pkl")
G = pd.read_pickle("G.pkl")
G = G[G.competition == "002"].drop_duplicates("game_id")
games = {r.game_id: r for r in G.itertuples()}
L = L[L.game_id.isin(games) & L.points.notna()]
L = L[(L.participation == "played") | (L.points > 0) | (L.minutes.fillna(0) > 0)]
import gzip

# The archive cannot say whether a scoreless player without minutes entered the game. Only there, the NBA log decides.
entered = set(gzip.open("zeros.gz", "rt").read().split("\n"))
doubt = L.minutes.isna() & (L.points == 0)
L = L[~doubt | (L.game_id + " " + L.player_id.astype(str)).isin(entered)]
doubtful = int(doubt.sum())
L = L.assign(day=L.game_id.map(lambda g: games[g].played_on)).sort_values(["day", "game_id"])
byplayer = defaultdict(list)
bygame = defaultdict(list)
for r in L[["game_id", "player_id", "player_name", "team_id", "points", "minutes", "rebounds", "assists", "day"]].itertuples(index=False):
    byplayer[r.player_id].append(r)
    bygame[r.game_id].append(r)
byday = defaultdict(list)
for g in games.values():
    byday[g.played_on].append(g)


def season(gid):
    return int(gid[3:5]) + (2000 if int(gid[3:5]) < 40 else 1900)


form = defaultdict(list)
for g in sorted(games.values(), key=lambda g: g.played_on):
    form[(season(g.game_id), g.home_id)].append((g.played_on, g.home_score > g.away_score))
    form[(season(g.game_id), g.away_id)].append((g.played_on, g.away_score > g.home_score))
clamp = lambda x, lo=D(0), hi=D(100): max(lo, min(hi, x))


def share(b, f):
    return D(100) * sum(map(f, b)) / len(b)


def season_stories(day):
    out = []
    for g in byday[day]:
        for r in bygame[g.game_id]:
            hist = [x for x in byplayer[r.player_id] if x.day <= day]
            cur = [x for x in hist if season(x.game_id) == season(g.game_id)]
            base = [int(x.points) for x in cur if x.day < day]
            allb = [int(x.points) for x in hist if x.day < day]
            if len(base) < 5 and len(allb) < 82:
                continue
            P = int(r.points)
            own, opp, oid = (g.home_score, g.away_score, g.away_id) if r.team_id == g.home_id else (g.away_score, g.home_score, g.home_id)
            b4 = [w for d, w in form[(season(g.game_id), oid)] if d < day]
            stakes = D(40) + 2 * max(0, 20 - abs(int(own) - int(opp))) + (10 if own > opp else 0) + (D(10) * sum(b4) / len(b4) - 5 if b4 else 0)

            def total(a, b, c, d, e):
                return D(".25") * a + D(".25") * b + D(".15") * c + D(".15") * stakes + D(".10") * d + D(".10") * e

            def big(base, career=False):
                hi = max(base)
                avg = D(sum(base)) / len(base)
                return total(
                    D(100) if career else share(base, lambda x: x < P // 10 * 10),
                    clamp((P - avg) * 100 / 30),
                    clamp(D(P) * 100 / 60),
                    D(100 if P > hi else 50 if P == hi else 0),
                    clamp(D(200) * P / int(own)),
                )

            full = len(base) >= 5
            avg = D(sum(base)) / len(base) if full else D(0)
            med = D(str(st.median(base))) if full else D(0)
            hi = max(base) if full else 0
            c = []
            if not full:
                pass
            elif P >= 20 and P > hi:
                c.append(("season-high", big(base), hi, len(base), avg))
            elif P >= 50:
                c.append(("scoring", big(base), hi, len(base), avg))
            if avg - P >= 15 and P * 2 <= avg and med - P >= 10 and (r.minutes or 0) >= 20:
                lo = min(base)
                c.append(
                    (
                        "slump",
                        total(
                            share(base, lambda x: x > P),
                            clamp((avg - P) * 100 / 30),
                            clamp((med - P) * 100 / 30),
                            D(100 if P < lo else 50 if P == lo else 0),
                            (avg - P) * 100 / avg,
                        ),
                        hi,
                        len(base),
                        avg,
                    )
                )
            k = len(base) - 2
            if k >= 5:
                e, rc = base[:k], base[k:] + [P]
                fl = min(rc)
                ea = D(sum(e)) / len(e)
                ra = D(sum(rc)) / 3
                if fl >= 20 and fl >= ea + 10:
                    c.append(
                        (
                            "streak",
                            total(
                                share(e, lambda x: x < fl),
                                clamp((ra - ea) * 100 / 30),
                                clamp(ra * 100 / 60),
                                share(rc, lambda x: x > max(e)),
                                D(100) * fl / ra,
                            ),
                            hi,
                            len(base),
                            avg,
                        )
                    )
            if P >= 20 and len(allb) >= 82 and P > max(allb) and all(season(x.game_id) > 1996 for x in hist):
                s = max([big(allb, True)] + [x[1] for x in c])
                c = [("career-high", s, max(allb), len(allb), D(sum(allb)) / len(allb))]
            if c:
                order = {"career-high": 0, "season-high": 1, "slump": 2, "streak": 3, "scoring": 4}
                b = sorted(c, key=lambda x: (-x[1], order[x[0]]))[0]
                if b[1] >= 50:
                    out.append(
                        dict(
                            angle=b[0],
                            score=b[1],
                            prior=b[2],
                            n=b[3],
                            avg=b[4],
                            game=g.game_id,
                            player=int(r.player_id),
                            name=r.player_name,
                            points=P,
                            team=int(r.team_id),
                        )
                    )
    return sorted(out, key=lambda s: (-s["score"], -s["n"], f"{s['game']}:{s['player']}"))


def single(day):
    out = []
    for g in byday[day]:
        for r in bygame[g.game_id]:
            own = g.home_score if r.team_id == g.home_id else g.away_score
            P = int(r.points)
            o = int(own) - P
            if P >= 30 and P > o:
                out.append(
                    dict(angle="share", pr=200 + P - o, game=g.game_id, player=int(r.player_id), name=r.player_name, points=P, team=int(r.team_id))
                )
            elif P >= 50:
                out.append(
                    dict(angle="scoring", pr=100 + P, game=g.game_id, player=int(r.player_id), name=r.player_name, points=P, team=int(r.team_id))
                )
        if abs(g.home_score - g.away_score) == 1:
            out.append(
                dict(
                    angle="finish",
                    pr=100,
                    game=g.game_id,
                    player=None,
                    name=None,
                    points=None,
                    team=int(g.home_id if g.home_score > g.away_score else g.away_id),
                )
            )
    return sorted(out, key=lambda s: (-s["pr"], s["game"], s["player"] or 0))


def expected(day):
    s = season_stories(day)
    one = single(day)
    lead = s[0] if s and s[0]["score"] >= 75 else (one or s or [None])[0]
    if lead is None:
        return []
    seen = set()
    out = []
    for x in [lead] + [y for y in s if y is not lead] + one:
        k = (x["game"], x["player"] or x["angle"])
        if k not in seen:
            seen.add(k)
            out.append(x)
    return out[:10]
