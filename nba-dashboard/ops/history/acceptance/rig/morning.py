#!/usr/bin/env python3
"""Rehearse one morning at a time against an isolated database, recorded NBA answers and a fake Telegram.
morning.py STREAM scenario...   STREAM names the database copy (m1, m2, m3)."""

import glob
import json
import os
import subprocess as sp
import sys
import threading
import time
import traceback
import urllib.request

os.chdir(os.path.expanduser("~/netball-data/rehearsal"))
ST = sys.argv[1]
ED = "2027-01-02"
DAY = "2027-01-01"
TG = "http://127.0.0.1:18080/control/"
OWNER = 777
IMG = "netball-rehearsal-rig"


def sh(*a, **k):
    return sp.run(a, text=True, capture_output=True, **k)


def psql(q, db=None):
    r = sh("docker", "exec", "netball-rehearsal-db2", "psql", "-qAtU", "postgres", "-d", db or ST, "-v", "ON_ERROR_STOP=1", "-c", q)
    assert r.returncode == 0, r.stderr
    return r.stdout.strip()


class M:
    def __init__(s, name, fresh=False, ed=ED):
        s.n = f"sc-{name}"
        s.ed = ed
        s.log = []
        d = f"runs/{s.n}"
        if os.path.exists(d):
            sh("docker", "run", "--rm", "-v", os.getcwd() + "/runs:/r", "--entrypoint", "rm", "netball-rehearsal-rig", "-rf", "/r/" + s.n)
        os.makedirs(d + "/desk/public")
        os.makedirs(d + "/scenario")
        s.desk = d + "/desk"
        s.sc = d + "/scenario"
        for f in glob.glob("logs/log-*.json"):
            os.link(f, f"{s.desk}/{os.path.basename(f)}")
        if fresh:
            forget()
        else:
            remember()

    def cmd(s, t, *c, kill=None, name=None):
        cn = f"{s.n}-{t.replace(':', '')}-{time.time_ns() % 10**6}"
        utc = sh("date", "-u", "-d", f'TZ="America/Chicago" {s.ed} {t}', "+%F %T").stdout.strip()
        a = [
            "docker",
            "run",
            "--rm",
            "--name",
            cn,
            "--network",
            "netball-rehearsal",
            "-e",
            "DESK_DIR=/desk",
            "-e",
            "TELEGRAM_OWNER_ID=777",
            "-e",
            "SSL_CERT_FILE=/c/cert.pem",
            "-e",
            "FAKETIME=@" + utc,
            "-e",
            f"ConnectionStrings__Default=Host=netball-rehearsal-db2;Username=postgres;Database={ST}",
            "-v",
            f"{os.getcwd()}/{s.desk}:/desk",
            "-v",
            f"{os.getcwd()}/{s.sc}:/scenario:ro",
            "-v",
            os.getcwd() + "/frozen:/frozen:ro",
        ]
        if c[0] == "telegram":
            a[3:3] = ["-d"]
        p = sp.Popen(a + [IMG, "desk", *c], text=True, stdout=sp.PIPE, stderr=sp.PIPE)
        if c[0] == "telegram":
            p.wait()
            s.bot = cn
            return cn
        if kill is not None:
            time.sleep(kill)
            sh("docker", "kill", cn)
        o, e = p.communicate()
        s.log.append((t, *c, p.returncode, e.strip()[-400:]))
        s.out = o + e
        return p.returncode

    def m(s, t):
        return s.cmd(t, "morning")

    def pub(s):
        f = f"{s.desk}/public/{s.ed}.json"
        return open(f).read() if os.path.exists(f) else None

    def issue(s):
        return json.loads(s.pub()) if s.pub() else None

    def draft(s):
        f = f"{s.desk}/{s.ed}.json"
        return json.load(open(f)) if os.path.exists(f) else None

    def over(s, endpoint, obj):
        f = f"{s.sc}/{endpoint}"
        open(f + ".t", "w").write("" if obj is None else json.dumps(obj))
        os.replace(f + ".t", f)

    def clear(s):
        [os.remove(f) for f in glob.glob(s.sc + "/*")]

    def stopbot(s):
        r = sh("docker", "logs", s.bot)
        sh("docker", "rm", "-f", s.bot)
        return r.stdout + r.stderr


def forget():
    psql(
        f"""delete from "PlayerGameAdvanced" where "GameId" in (select "Id" from "Games" where "Date">='{DAY}');delete from "PlayerGameStats" where "GameId" in (select "Id" from "Games" where "Date">='{DAY}');delete from "SyncStates" where "Key" in (select 'boxscore_'||"Id" from "Games" where "Date">='{DAY}') or "Key" like 'boxscore_retry_00226004%';delete from "Games" where "Date">='{DAY}'"""
    )


def remember():
    forget()
    for t in ("Games", "PlayerGameStats", "PlayerGameAdvanced", "SyncStates"):
        psql(f'insert into "{t}" select * from good."{t}" on conflict do nothing')


def frozen(k):
    (f,) = [f for f in glob.glob("frozen/*") if k in f and ".tmp" not in f]
    return json.load(open(f))


def board():
    return frozen("scoreboardv2_GameDate=01_2F01_2F2027")


def tg(p, b=None):
    return json.load(
        urllib.request.urlopen(urllib.request.Request(TG + p, json.dumps(b or {}).encode(), {"content-type": "application/json"}), timeout=10)
    )


def idle():
    for _ in range(80):
        time.sleep(0.4)
        if tg("pending") == 0:
            time.sleep(0.6)
            return
    raise AssertionError("Telegram updates were not consumed")


def card():
    c = [x for x in tg("log") if x["body"].get("reply_markup", {}).get("inline_keyboard") is not None][-1]
    mid = c["body"].get("message_id") or c["result"]["message_id"]
    b = c["body"]
    text = b.get("text") or b.get("caption") or (b.get("media") or {}).get("caption") or ""
    return text, {b["text"]: b["callback_data"] for r in c["body"]["reply_markup"]["inline_keyboard"] for b in r}, mid


def waitcard():
    for _ in range(80):
        time.sleep(0.5)
        try:
            return card()
        except IndexError:
            pass
    raise AssertionError("no card")


def tap(label, sender=OWNER, data=None, mid=None):
    t, b, m = card()
    data = data or next(v for k, v in b.items() if k.startswith(label))
    n = len(tg("log"))
    tg(
        "push",
        {
            "callback_query": {
                "id": str(time.time_ns()),
                "from": {"id": sender},
                "data": data,
                "message": {"message_id": mid or m, "chat": {"id": sender, "type": "private"}},
            }
        },
    )
    for _ in range(60):
        time.sleep(0.3)
        a = [x for x in tg("log")[n:] if x["method"] == "answerCallbackQuery"]
        if a:
            time.sleep(1)
            return a[-1]["body"]["text"]
    raise AssertionError("no answer to " + label)


def say(text, reply=None, sender=OWNER):
    n = len(tg("log"))
    msg = {"message_id": 9, "from": {"id": sender}, "chat": {"id": sender, "type": "private"}, "text": text}
    if reply:
        msg["reply_to_message"] = {"message_id": reply}
    tg("push", {"message": msg})
    idle()
    a = [x["body"]["text"] for x in tg("log")[n:] if x["method"] == "sendMessage"]
    return a[0] if a else None


def go(k):
    """Open story k, from whatever screen the card shows."""
    for _ in range(4):
        b = card()[1]
        if any(x.startswith("See all") for x in b):
            break
        tap("Front page" if "Front page" in b else "‹ Back")
    tap("See all")
    tap(str(k + 1))


def edit(k, label, text):
    """The bot's objection, or None once the words are saved."""
    go(k)
    tap("Words")
    tap(label)
    p = [x for x in tg("log") if x["method"] == "sendMessage" and x["body"].get("reply_markup", {}).get("force_reply")][-1]["result"]["message_id"]
    return say(text, p)


def ok(c, why):
    if not c:
        raise AssertionError(why)


def same(a, b):
    return json.dumps(a, sort_keys=True) == json.dumps(b, sort_keys=True)


CONTROL = lambda: json.load(open("control.json"))
R = {}


def sc(f):
    R[f.__name__] = f
    return f


@sc
def s01_normal_no_editor():
    m = M("s01", fresh=True)
    ok(m.m("06:00") == 0, "sync")
    ok(psql(f'select count(*) from "Games" where "Date"=\'{DAY}\'') == "6", "six games stored")
    for t in ("06:30", "06:45"):
        ok(m.m(t) == 0, t)
        ok(not m.pub(), "early publication")
    ok(m.m("07:00") == 0 and m.pub(), "published at 7")
    i = m.issue()
    ok(
        i["status"] == "complete"
        and len(i["stories"]) == 3
        and len(i["finals"]) == 6
        and len({x["teamId"] for x in i["stories"] + i["readingRoom"] + i["teamStories"]}) == 12,
        "complete edition",
    )
    b = m.pub()
    open("control.json", "w").write(b)
    for t in ("07:15", "07:45", "09:00"):
        ok(m.m(t) == 0, t)
        ok(m.pub() == b, "file changed after publication")
    return f"published 07:00, lead {i['stories'][0]['headline']}; later runs left the file alone"


@sc
def s02_other_lead():
    m = M("s02")
    tg("reset")
    m.m("06:30")
    m.cmd("06:31", "telegram")
    waitcard()
    ok(tg("log")[0]["method"] == "sendPhoto" and tg("log")[0]["body"]["photo"]["jpeg"], "picture card")
    go(1)
    want = m.draft()["list"]["stories"][1]["headline"]
    ok(tap("Make it the lead") == "New lead", "choose")
    log = m.stopbot()
    m.m("06:45")
    ok(m.m("07:00") == 0, "publish")
    ok(m.issue()["stories"][0]["headline"] == want, "lead")
    return "editor's lead printed: " + want


@sc
def s03_headline_and_intro():
    m = M("s03")
    tg("reset")
    m.m("06:30")
    m.cmd("06:31", "telegram")
    waitcard()
    k, s = next((k, s) for k, s in enumerate(m.draft()["list"]["stories"]) if s["angle"] == "season-high")
    last = s["player"].split()[-1]
    H = f"{last} scored {s['points']} points"
    I = f"{s['player']} scored {s['points']} points."
    go(k)
    ok(tap("Make it the lead") == "New lead", "lead")
    for label, words in (("Headline", H), ("Intro", I), ("Add tagline", H)):
        a = edit(k, label, words)
        ok(a is None, a)
    bad = edit(k, "Headline", f"{last} scored 61, the most in history")
    ok(bad, "false claim accepted")
    bad = bad.split("\n")[0]
    go(k)
    tap("Move")
    ok(tap("Brief 1") == "Moved", "move")
    m.m("06:45")
    pages = [x["headline"] for x in m.draft()["list"]["stories"]]
    m.stopbot()
    ok(m.m("07:00") == 0, "publish")
    i = m.issue()
    x = next(x for x in i["stories"] if x["playerId"] == s["playerId"])
    ok(x["headline"] == H and (x["deck"] == I or I in x["body"]) and i["stories"].index(x) == 1, json.dumps(x)[:300])
    return f"own words kept through a move to Brief 1; a false headline was refused: {bad}"


@sc
def s04_telegram_unavailable():
    m = M("s04")
    tg("reset")
    tg("down", {"down": True})
    m.m("06:30")
    m.cmd("06:31", "telegram")
    time.sleep(6)
    m.m("06:45")
    ok(m.m("07:00") == 0 and m.pub(), "publish")
    l = m.stopbot()
    tg("down", {"down": False})
    ok("Retrying" in l and "REHEARSAL" not in l, l[-300:])
    ok(same(m.issue(), CONTROL()), "differs from the normal paper")
    return "listener kept retrying, paper identical to the normal one"


@sc
def s05_hold_and_release():
    m = M("s05")
    tg("reset")
    m.m("06:30")
    m.cmd("06:31", "telegram")
    waitcard()
    ok(tap("Hold") == "Held", "hold")
    ok("Release hold" in card()[1], "release button")
    m.stopbot()
    codes = [m.m(t) for t in ("06:45", "07:00", "07:15", "07:45", "08:30", "08:45", "09:00")]
    ok(not m.pub(), "held paper published")
    ok(codes[-1] == 2, f"codes {codes}")
    m2 = M("s05b")
    tg("reset")
    m2.m("06:30")
    m2.cmd("06:31", "telegram")
    waitcard()
    tap("Hold")
    ok(tap("Release") == "Released", "release")
    m2.stopbot()
    m2.m("07:00")
    ok(same(m2.issue(), CONTROL()), "released paper")
    return f"hold survived every run (exit codes {codes}); released hold published the normal paper"


@sc
def s06_restart_during_draft():
    d = [1.2, 2, 8, 9, 9.5, 10, 10.5, 11]
    for k in d:
        m = M("s06")
        m.cmd("06:30", "morning", kill=k)
        f = m.draft() if os.path.exists(f"{m.desk}/{ED}.json") else None
        ok(not m.pub(), "early")
        ok(m.m("06:45") == 0 and m.draft()["status"] == "ready", f"no draft after kill at {k}: {m.out[-300:]}")
    ok(m.m("07:00") == 0, "publish")
    ok(same(m.issue(), CONTROL()), "differs")
    return f"killed {len(d)} times at {d} s; the next run always recovered"


@sc
def s07_restart_during_publication():
    n = 0
    d = [1.5, 7.5, 8, 8.4, 8.8, 9.2, 9.6, 10, 10.5]
    for k in d:
        m = M("s07")
        m.m("06:30")
        m.cmd("07:00", "morning", kill=k)
        n += bool(m.pub())
        if m.pub():
            json.loads(m.pub())
        ok(m.m("07:15") == 0, f"{k}: {m.out[-300:]}")
        ok(same(m.issue(), CONTROL()), f"differs after kill at {k}")
        ok(len(glob.glob(m.desk + "/public/*.json")) == 1, "one file")
    return f"killed at {d} s, {n} after the file was out; always one whole, identical paper by 07:15"


@sc
def s08_duplicate_scheduler():
    m = M("s08")
    m.m("06:30")
    rc = []
    T = [threading.Thread(target=lambda: rc.append(m.m("07:00"))) for _ in range(3)]
    [t.start() for t in T]
    [t.join() for t in T]
    ok(same(m.issue(), CONTROL()), "differs")
    ok(rc.count(0) >= 1, str(rc))
    ok(len(glob.glob(m.desk + "/public/*")) == 1, "files")
    return f"three runs at once, exit codes {sorted(rc)}, one paper"


def missing(ep, name):
    g = "0022600489"
    m = M(name, fresh=True)
    m.over(f"{ep}_GameID={g}", None)
    m.m("06:00")
    m.m("06:30")
    m.m("06:45")
    m.m("07:00")
    ok(not m.pub(), "published with a missing box")
    w = m.draft()["status"]
    m.clear()
    ok(m.m("07:15") == 0 and m.pub(), "recovery: " + m.out[-300:])
    ok(same(m.issue(), CONTROL()), "differs")
    b = M(name + "b", fresh=True)
    b.over(f"{ep}_GameID={g}", None)
    b.m("06:00")
    b.m("06:30")
    b.m("07:00")
    ok(not b.pub(), "early")
    b.m("08:30")
    i = b.issue()
    ok(i and i["status"] != "complete" and not i["stories"] and not i.get("teamStories"), "limited edition")
    return f"waited ({w}), published whole at 07:15 once the box arrived; if it never arrives, 08:30 prints {len(i['finals'])} checked finals and says why: {i['reason']}"


@sc
def s09_missing_traditional():
    return missing("boxscoretraditionalv3", "s09")


@sc
def s10_missing_advanced():
    return missing("boxscoreadvancedv3", "s10")


def fifty(m, pts):
    """Jaylen Brown really scored 30. Every NBA answer here says pts instead, consistently."""
    g, p, team = "0022600489", 1627759, 1610612755
    add = pts - 30
    b = board()
    ls = next(s for s in b["resultSets"] if s["name"] == "LineScore")
    i = ls["headers"].index("PTS")
    for r in ls["rowSet"]:
        if r[ls["headers"].index("GAME_ID")] == g and r[ls["headers"].index("TEAM_ID")] == team:
            r[i] += add
    t = frozen("boxscoretraditionalv3_GameID=" + g)
    for side in ("homeTeam", "awayTeam"):
        for q in t["boxScoreTraditional"][side]["players"]:
            if q["personId"] == p:
                q["statistics"]["points"] += add
    l = frozen("leaguegamelog_Counter=0_Direction=ASC_LeagueID=00_PlayerOrTeam=P_Season=2026-27")
    s = l["resultSets"][0]
    h = s["headers"]
    for r in s["rowSet"]:
        if r[h.index("GAME_ID")] == g and r[h.index("PLAYER_ID")] == p:
            r[h.index("PTS")] += add
    m.over("scoreboardv2", b)
    m.over("boxscoretraditionalv3_GameID=" + g, t)
    m.over("leaguegamelog_Counter=0_Direction=ASC_LeagueID=00_PlayerOrTeam=P_Season=2026-27_SeasonType=Regular_20Season_Sorter=DATE", l)


@sc
def s11_score_corrected():
    m = M("s11", fresh=True)
    tg("reset")
    fifty(m, 50)
    m.m("06:00")
    m.m("06:30")
    h = [s["headline"] for s in m.draft()["list"]["stories"]]
    ok(any("50" in x for x in h), str(h))
    m.cmd("06:31", "telegram")
    waitcard()
    k = next(i for i, s in enumerate(m.draft()["list"]["stories"]) if s["points"] == 50)
    a = edit(k, "Headline", "Brown scored 50 points")
    ok(a is None, a)
    fifty(m, 49)
    m.m("06:45")
    m.m("07:00")
    m.m("07:15")
    time.sleep(3)
    ok("Evidence changed" in card()[0], "the editor was not told: " + card()[0])
    m.stopbot()
    i = m.issue()
    ok(i, "not published: " + json.dumps(m.draft())[:300])
    txt = json.dumps(i)
    ok(any(x["points"] == 49 if "points" in x else "49" in x["headline"] for x in i["stories"]), "the corrected story is missing")
    ok("Brown scored 50" not in txt and '"50"' not in txt and "50 points" not in txt, "the old 50 was printed")
    return f"draft said {[x for x in h if '50' in x]}; paper says {[s['headline'] for s in i['stories']]}; finals {[f for f in i['finals'] if 'PHI' in f]}; team story {[s['headline'] for s in i['teamStories'] if s['place'] == 'Philadelphia']}"


@sc
def s12_late_slate():
    m = M("s12", fresh=True)
    b = board()
    gh = next(s for s in b["resultSets"] if s["name"] == "GameHeader")
    r = next(r for r in gh["rowSet"] if "0022600491" in r)
    r[gh["headers"].index("GAME_STATUS_ID")] = 2
    r[gh["headers"].index("GAME_STATUS_TEXT")] = "Q4 2:11"
    m.over("scoreboardv2", b)
    m.over("boxscoretraditionalv3_GameID=0022600491", None)
    m.over("boxscoreadvancedv3_GameID=0022600491", None)
    for t in ("06:00", "06:30", "07:00", "07:15"):
        m.m(t)
        ok(not m.pub(), t + " published an unfinished night")
    m.clear()
    ok(m.m("07:30") == 0 and same(m.issue(), CONTROL()), "late game")
    b2 = M("s12b", fresh=True)
    b2.over("scoreboardv2", b)
    b2.over("boxscoretraditionalv3_GameID=0022600491", None)
    b2.over("boxscoreadvancedv3_GameID=0022600491", None)
    b2.m("06:00")
    b2.m("06:30")
    b2.m("08:30")
    i = b2.issue()
    ok(i and i["status"] != "complete" and not i["stories"] and len(i["finals"]) == 5, json.dumps(i)[:300])
    return f"waited, then printed the whole paper at 07:30; if the game never ends, 08:30 prints 5 finals: {i['reason']}"


@sc
def s13_no_games():
    m = M("s13", ed="2026-12-25")
    [m.m(t) for t in ("06:00", "06:30", "06:45")]
    ok(m.m("07:00") == 0 and m.pub(), m.out[-400:])
    i = m.issue()
    ok(i["schedule"] == "confirmedEmpty" and not i["stories"], json.dumps(i)[:300])
    return f"printed as a confirmed day off at 07:00, with {'this day in history' if i.get('onThisDay') else 'no history item'}"


@sc
def s14_nba_outage():
    m = M("s14", fresh=True)
    old = json.dumps(CONTROL())
    open(f"{m.desk}/public/2027-01-01.json", "w").write(old)
    open(f"{m.sc}/offline", "w").close()
    codes = {t: m.m(t) for t in ("06:00", "06:30", "06:45", "07:00", "07:45", "08:15")}
    ok(not m.pub(), "published in an outage")
    codes["08:30"] = m.m("08:30")
    codes["09:00"] = m.m("09:00")
    i = m.issue()
    ok(open(f"{m.desk}/public/2027-01-01.json").read() == old, "yesterday's paper changed")
    if i:
        ok(i["schedule"] == "unconfirmed" and not i["stories"] and not i["finals"] and i.get("onThisDay"), json.dumps(i)[:400])
    return (
        f"exit codes {codes}; "
        + (
            f"at 08:30 only a dated history item, marked {i['status']}/{i['schedule']}: {i['reason']}"
            if i
            else "nothing published, a gap was reported"
        )
        + "; yesterday's file untouched"
    )


@sc
def s15_corrupt_published():
    out = []
    for name, body in (
        ("cut", json.dumps(CONTROL())[:5000]),
        ("empty", ""),
        ("no reading room", json.dumps({**CONTROL(), "readingRoom": 5})),
        ("wrong date", json.dumps({**CONTROL(), "edition": "2026-12-31"})),
    ):
        m = M("s15")
        m.m("06:30")
        f = f"{m.desk}/public/{ED}.json"
        open(f, "w").write(body)
        c = [m.m(t) for t in ("07:00", "09:00")]
        ok(open(f).read() == body, name + " was overwritten")
        ok(0 not in c, f"{name} accepted {c}")
        out.append(f"{name} {c}")
    return "never overwritten, always reported: " + "; ".join(out)


@sc
def s16_lock_held():
    m = M("s16")
    m.m("06:30")
    d = open(f"{m.desk}/{ED}.json").read()
    r = []
    for l in (".morning.lock", ".lock"):
        h = sp.Popen(
            [
                "docker",
                "run",
                "--rm",
                "--name",
                m.n + "-hold",
                "-v",
                f"{os.getcwd()}/{m.desk}:/desk",
                "-e",
                "LD_PRELOAD=",
                "--entrypoint",
                "flock",
                "netball-rehearsal-rig",
                "/desk/" + l,
                "sleep",
                "60",
            ]
        )
        time.sleep(2)
        r.append(m.m("07:00"))
        ok(not m.pub(), "published past a lock")
        ok(open(f"{m.desk}/{ED}.json").read() == d, "draft changed")
        sh("docker", "kill", m.n + "-hold")
        h.wait()
    ok(0 not in r, str(r))
    ok(m.m("07:15") == 0 and same(m.issue(), CONTROL()), "recovery")
    return f"both locks respected (exit codes {r}); the next run published"


@sc
def s18_previous_edition_visible():
    m = M("s18")
    old = json.dumps({**CONTROL(), "edition": "2027-01-01"})
    p = f"{m.desk}/public/2027-01-01.json"
    open(p, "w").write(old)
    m.over("scoreboardv2", None)
    [m.m(t) for t in ("06:30", "07:00", "07:15")]
    ok(open(p).read() == old and not m.pub(), "old paper")
    m.clear()
    m.m("07:30")
    ok(m.pub() and open(p).read() == old, "after recovery")
    return "yesterday's paper stayed in place through the failure and after today's came out"


if __name__ == "__main__":
    for k in sys.argv[2:]:
        n, f = next((n, f) for n, f in R.items() if n.startswith(k))
        t = time.time()
        try:
            r = ("PASS", f())
        except Exception as e:
            for c in sh("docker", "ps", "-aq", "--filter", f"name=sc-{k}").stdout.split():
                sh("docker", "rm", "-f", c)
            r = ("FAIL", f"{type(e).__name__}: {e}")
            traceback.print_exc()
        print(json.dumps({"scenario": n, "result": r[0], "detail": r[1], "seconds": round(time.time() - t)}, ensure_ascii=False), flush=True)
        open("scenarios.jsonl", "a").write(json.dumps({"scenario": n, "result": r[0], "detail": r[1]}, ensure_ascii=False) + "\n")
