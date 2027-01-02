"""The twenty wider kinds of story, recomputed from the archive. Shares no code or data with the worker.

kinds(day, proven) lists every story the rules allow, with its score and the words that must be printed.
proven says whether the desk could trust the whole league's season log, which "nobody else" claims need."""

import datetime as dt
from decimal import Decimal as D

from oracle import *

B = pd.read_csv("detail.csv.gz", dtype={"game_id": str}).drop_duplicates(["game_id", "player_id"])
B = {(r.game_id, r.player_id): r for r in B.itertuples(index=False)}
# The archive differs here from both NBA sources, the season log and the box score, which agree with each other.
# Kyle O'Quinn was +29 on March 17, 2018, and Dyson Daniels had 5 assists on October 23, 2026.
B["0021701038", 203124] = B["0021701038", 203124]._replace(pm=29.0)
for rows in (bygame["0022600094"], byplayer[1630700]):
    rows[:] = [r._replace(assists=5) if (r.game_id, r.player_id) == ("0022600094", 1630700) else r for r in rows]
OPEN = {}
for g in sorted(games.values(), key=lambda g: g.played_on):
    OPEN.setdefault(season(g.game_id), g.played_on)
results = defaultdict(list)
for g in sorted(games.values(), key=lambda g: (g.played_on, g.game_id)):
    results[g.home_id].append((g.played_on, g.game_id, g.away_id, int(g.home_score), int(g.away_score)))
    results[g.away_id].append((g.played_on, g.game_id, g.home_id, int(g.away_score), int(g.home_score)))
longday = lambda d: (lambda x: f"{x:%B} {x.day}, {x.year}")(dt.date.fromisoformat(d))
gap = lambda a, b: (dt.date.fromisoformat(b) - dt.date.fromisoformat(a)).days
ordinal = lambda n: f"{n}{'th' if n % 100 in (11, 12, 13) else {1: 'st', 2: 'nd', 3: 'rd'}.get(n % 10, 'th')}"
line = lambda x: (int(x.points), int(x.rebounds), int(x.assists))
years = defaultdict(list)
for r in L.itertuples(index=False):
    years[season(r.game_id)].append(r)


def kinds(day, proven):
    out = []
    for g in sorted(byday[day], key=lambda g: g.game_id):
        y = season(g.game_id)
        late = proven and gap(OPEN[y], day) >= 21
        so_far = [x for x in years[y] if x.day <= day]
        box = sorted(bygame[g.game_id], key=lambda x: x.player_id)
        b = {x.player_id: B[g.game_id, x.player_id] for x in box}
        side = lambda t: (int(g.home_score), int(g.away_score), g.away_id) if t == g.home_id else (int(g.away_score), int(g.home_score), g.home_id)

        def add(angle, score, team, player=None, head=(), deck=(), figure=None):
            out.append(dict(angle=angle, score=min(D(str(score)), D(99)), game=g.game_id, team=team, player=player,
                            head=[str(h) for h in head], deck=[str(d) for d in deck], figure=figure))  # fmt: skip

        def most(stat, value, noun):
            only = late and sum(stat(x) >= value for x in so_far) == 1
            return (10, [f"It was the most {noun} by anyone in a regular-season game this season."]) if only else (0, [])

        for x in box:
            p, r, a = line(x)
            e = b[x.player_id]
            stl, blk, pid, t = int(e.steals), int(e.blocks), x.player_id, x.team_id
            own, opp, foe = side(t)
            mine = [z for z in byplayer[pid] if z.day <= day and season(z.game_id) == y]
            before = [z for z in mine if z.day < day]
            if p >= 20 and r >= 8 and a >= 8 and late and sum(z.points >= p and z.rebounds >= r and z.assists >= a for z in so_far) == 1:
                add("unmatched", 72 + (p - 20) * 0.5, t, pid, [p, f"{r} rebounds", f"{a} assists", "Nobody else has matched", "in a regular-season game this season"])
            tens = [n for n in (p, r, a, stl, blk) if n >= 10]
            if len(tens) >= 3:
                td = lambda z: sum(n >= 10 for n in (*line(z), B[z.game_id, pid].steals, B[z.game_id, pid].blocks)) >= 3
                add("triple-double", 50 + (p - 10) * 0.5 + max(0, r - 10) + max(0, a - 10) + (40 if len(tens) > 3 else 0), t, pid,
                    [*tens, "quadruple-double" if len(tens) > 3 else "triple-double"], [f"{ordinal(1 + sum(map(td, before)))} triple-double of the season"])  # fmt: skip
            elif p >= 20 and len(tens) == 2 and min(r, a) >= 9 and 9 in (r, a):
                add("one-short", 52 + (p - 20) * 0.5 + max(r, a) - 10, t, pid, [f"one {'rebound' if r == 9 else 'assist'} short"], [p, r, a])
            if r >= 20:
                m = most(lambda z: z.rebounds, r, "rebounds")
                add("glass", 55 + (r - 20) * 3 + m[0], t, pid, [f"{r} rebounds"], m[1], r)
            if a >= 15:
                m = most(lambda z: z.assists, a, "assists")
                add("passing", 55 + (a - 15) * 4 + m[0], t, pid, [f"{a} assists"], m[1], a)
            if before:
                off = gap(before[-1].day, day)
                if off >= 28 and p >= 20:
                    add("return", D(60) + D(off - 28) / D(7) * 2 + p - 20, t, pid, [p, f"{off} days"], [longday(before[-1].day)])

                def run(f):
                    n = 0
                    for z in reversed(mine):
                        if not f(z):
                            break
                        n += 1
                    return n

                n30, n20, dd = run(lambda z: z.points >= 30), run(lambda z: z.points >= 20), run(lambda z: sum(n >= 10 for n in line(z)) >= 2)
                for n, least, score, words in (
                    (n30, 5, 62 + (n30 - 5) * 4, "at least 30"),
                    (n20, 15, 55 + n20 - 15, "at least 20"),
                    (dd, 10, 54 + (dd - 10) * 1.5, "a double-double"),
                ):
                    if n >= least and n % 5 == 0:
                        # A run since opening night can reach back into last season, so it may not be called the whole run.
                        said = f"in every regular-season game played this season, {n} in all" if n == len(mine) else f"in {n} straight"
                        add("long-run", score, t, pid, [words, said], [longday(mine[-n].day)], n)
                        break
            if p >= 20:
                career = [z for z in byplayer[pid] if z.day < day and season(z.game_id) >= max(1996, y - 8)]
                stay = [z for z in career if z.team_id == foe]
                if len(stay) >= 41:
                    left = stay[-1].day
                    met = {q[1] for q in results[foe]}
                    if not any(z.game_id in met for z in career if z.day > left):
                        add("old-team", 66 + p - 20, t, pid, [p, "first regular-season game against"], [longday(left)])
            if stl + blk >= 7:
                f = lambda z: int(B[z.game_id, z.player_id].steals) * (stl > 0) + int(B[z.game_id, z.player_id].blocks) * (blk > 0)
                m = most(f, stl + blk, "steals" if not blk else "blocks" if not stl else "steals and blocks combined")
                add("defense", 52 + (stl + blk - 7) * 8 + m[0], t, pid, [n for n in (stl, blk) if n], m[1], stl + blk)
            threes = int(e.tpm)
            if threes >= 8:
                m = most(lambda z: B[z.game_id, z.player_id].tpm, threes, "threes")
                add("threes", 56 + (threes - 8) * 6 + m[0], t, pid, [f"{threes} threes"], m[1], threes)
            if e.fgm >= 8 and e.fgm == e.fga:
                add("perfect", 62 + (int(e.fgm) - 8) * 4, t, pid, [f"took {int(e.fgm)} shots"], [p], f"{int(e.fgm)}–{int(e.fgm)}")
            if p >= 20 and x.minutes < 20:
                add("quick", 54 + (p - 20) * 2, t, pid, [p, "less than 20 minutes"], [f"{int(e.fgm)} of {int(e.fga)} shots"])
            start = {z.player_id for z in box if isinstance(b[z.player_id].pos, str) and b[z.player_id].pos.strip()}
            if p >= 20 and len(start) == 10 and pid not in start and sum(z.points >= p for z in box) == 1:
                add("bench", 48 + (p - 20) * 1.5, t, pid, [p, "off the bench"], [f"more than {max(int(z.points) for z in box if z.player_id in start)}."])
            if p <= 5 and e.pm >= 20 and own > opp and e.pm == max(z.pm for z in b.values()):
                add("quiet-star", 52 + (int(e.pm) - 20) * 1.5, t, pid, ["went scoreless" if p == 0 else f"scored {p}", f"by {int(e.pm)}"], [], f"+{int(e.pm)}")
        tops = [sorted((z for z in box if z.team_id == t), key=lambda z: (-z.points, z.player_id))[0] for t in (g.home_id, g.away_id)]
        if min(z.points for z in tops) >= 35:
            one, two = tops if tops[0].points >= tops[1].points else tops[::-1]
            add("duel", 64 + int(one.points) + int(two.points) - 70, one.team_id, one.player_id, [int(one.points), f"{int(two.points)}"])

        for t in (g.home_id, g.away_id):
            own, opp, foe = side(t)
            hist = [q for q in results[t] if q[0] <= day and season(q[1]) == y]
            theirs = [q for q in results[foe] if q[0] < day and season(q[1]) == y]
            won = lambda q: q[3] > q[4]
            prior = hist[:-1]

            def streak(seq):
                n = 0
                while n < len(seq) and won(seq[-1 - n]) == won(seq[-1]):
                    n += 1
                return n

            n, was = streak(hist), streak(prior)
            win = own > opp
            whole = n == len(hist)
            if win and (n == 7 or n >= 10 and n % 2 == 0):
                add("team-run", 55 + (n - 7) * 4, t, None, [f"opened the season with {n} straight wins" if whole else f"{ordinal(n)} straight"], [longday(hist[-n][0])], n)
            if not win and n >= 8 and n % 2 == 0:
                lastwin = [q[0] for q in prior if won(q)]
                add("team-skid", 50 + (n - 8) * 3, t, None, [f"opened the season with {n} straight losses" if whole else f"{ordinal(n)} straight"],
                    [longday(lastwin[-1])] if lastwin else [], n)  # fmt: skip
            if win and was >= 6 and not won(prior[-1]):
                add("snapped", 56 + (was - 6) * 3, t, None, [f"{was} straight", "opening the season" if was == len(prior) else "after"], [], was)
            if not win:
                continue
            s = streak(theirs)
            if s >= 6 and won(theirs[-1]):
                add("snapped", 62 + (s - 6) * 5, t, None, [f"{s} straight", "opened the season" if s == len(theirs) else "ended"], [], s)
            if len(prior) >= 15 and len(theirs) >= 15:
                w, v = sum(map(won, prior)), sum(map(won, theirs))
                d = D(v) / len(theirs) - D(w) / len(prior)
                if d >= D(".4"):
                    add("upset", D(66) + (d - D(".4")) * 80, t, None, [f"{w}–{len(prior) - w} before", f"{v}–{len(theirs) - v}"])
            met = [q for q in prior if q[2] == foe]
            if met and met[-1][3] - met[-1][4] <= -15 and own - opp - (met[-1][3] - met[-1][4]) >= 40:
                by = met[-1][4] - met[-1][3]
                add("reversal", 62 + own - opp + by - 40, t, None, [f"by {by},", f"by {own - opp}"], [longday(met[-1][0])], own - opp + by)
            old = [q for q in results[t] if q[2] == foe and q[0] < day and season(q[1]) >= max(1996, y - 8)]
            k = 0
            while k < len(old) and not won(old[-1 - k]):
                k += 1
            if k >= 8 and k < len(old):
                add("jinx", 60 + (k - 8) * 3, t, None, [f"after {k} straight"], [longday(old[-k - 1][0])], k)
            total = lambda team, f: sum(int(getattr(b[z.player_id], f)) for z in box if z.team_id == team)
            made, gave = total(t, "fgm"), total(foe, "fgm")
            if gave - made >= 7:
                extra = [(total(t, f) - total(foe, f), w) for f, w in (("tpm", "more three"), ("ftm", "more free throw"))]
                add("fewer-baskets", 64 + (gave - made - 7) * 4, t, None, [f"{gave - made} fewer shots"], [f"{n} {w}" for n, w in extra if n > 0], f"{made}–{gave}")
    return out


FAMILY = {k: f for f, ks in {
    "scoring": "career-high season-high scoring share duel", "run": "streak long-run", "around": "triple-double one-short unmatched glass passing",
    "shooting": "threes perfect", "role": "bench quick quiet-star", "comeback": "old-team return", "team": "team-run team-skid snapped jinx",
    "result": "upset reversal fewer-baskets finish"}.items() for k in ks.split()}  # fmt: skip


def ranking(day, proven):
    """Every story of the night, best first, one for each performance."""
    singles = [dict(x, score=D(60) if x["angle"] == "finish" else D("74.9"), head=[], deck=[], figure=None) for x in single(day)]
    told = [dict(x, head=[], deck=[], figure=None) for x in season_stories(day)]
    every = told + singles + [x for x in kinds(day, proven) if x["score"] >= 50]
    seen, out = set(), []
    for x in sorted(every, key=lambda x: -x["score"]):
        k = (x["game"], x["player"] or x["angle"])
        if k not in seen:
            seen.add(k)
            out.append(x)
    return out, every


def front(ranked):
    left, top = list(ranked), []
    fam = lambda x: FAMILY.get(x["angle"], x["angle"])
    while left and len(top) < 3:
        top.append(next((x for x in left if sum(fam(t) == fam(x) for t in top) < 2 and x["score"] >= left[0]["score"] - 20), left[0]))
        left.remove(top[-1])
    return (top + left)[:10]
