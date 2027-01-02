"""inputs.py PREFIX   Checksums of everything each edition read: recorded NBA answers and that night's stored rows.
Prints edition,answers,answers_sha256,stored_games,stored_sha256. Runs on the rehearsal host."""

import csv
import hashlib
import os
import re
import subprocess
import sys

os.chdir(os.path.expanduser("~/netball-data/rehearsal"))
STORED = """
select g."Date"::date, count(distinct g."Id"), encode(sha256(string_agg(concat_ws(',', g."Id", g."HomeTeamId", g."HomeScore",
  g."VisitorTeamId", g."VisitorScore", g."Status", p."PlayerId", p."TeamId", p."Minutes", p."Points", p."Rebounds", p."Assists"),
  ';' order by g."Id", p."PlayerId")::bytea), 'hex')
from "Games" g join "PlayerGameStats" p on p."GameId" = g."Id" group by 1"""
command = ["docker", "exec", "netball-rehearsal-db", "psql", "-qAtF,", "-U", "postgres", "-d", "base", "-c", STORED]
stored = {d: (n, sha) for d, n, sha in csv.reader(subprocess.run(command, capture_output=True, text=True, check=True).stdout.splitlines())}
out = csv.writer(sys.stdout)
seen = {}
for category, edition, day, _ in csv.reader(open("rig/dates.csv")):
    if category == "early":
        continue
    with open(f"runs/{sys.argv[1]}{edition}/desk/requests.log") as log:
        names = {re.sub(r"[^A-Za-z0-9=._-]", "_", line.split(" ", 1)[1].strip()) for line in log if "stats" not in line and "?" in line}
    digest = hashlib.sha256()
    found = 0
    for name in sorted(names):
        if os.path.exists(f"frozen/{name}"):
            if name not in seen:
                with open(f"frozen/{name}", "rb") as answer:
                    seen[name] = hashlib.sha256(answer.read()).hexdigest()
            digest.update(f"{name} {seen[name]}\n".encode())
            found += 1
    out.writerow([edition, found, digest.hexdigest(), *stored.get(day, (0, ""))])
