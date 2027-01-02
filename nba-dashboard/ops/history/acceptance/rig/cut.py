import glob
import json
import sys

y, d, out = int(sys.argv[1]), sys.argv[2], sys.argv[3]
lab = f"{y}-{(y + 1) % 100:02d}"
(f,) = glob.glob(f"frozen/leaguegamelog_*Season={lab}_*")
j = json.load(open(f))
s = j["resultSets"][0]
i = s["headers"].index("GAME_DATE")
s["rowSet"] = [r for r in s["rowSet"] if r[i][:10] <= d]
json.dump(j, open(out + "/" + f.split("/")[1], "w"))
