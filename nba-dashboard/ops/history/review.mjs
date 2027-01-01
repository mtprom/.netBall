// Feed the frozen slates on stdin and pass the matching worker output as a gzip file.
import assert from "node:assert/strict"
import { createHash } from "node:crypto"
import { readFileSync } from "node:fs"
import { createInterface } from "node:readline"
import { gunzipSync } from "node:zlib"
import { readPublished } from "../../nba-frontend/src/api/daily.ts"

const issues = gunzipSync(readFileSync(process.argv[2])).toString().trimEnd().split("\n")
const dates = new Set()
let complete = 0, leads = 0, stories = 0
console.log("edition,provider_date,input_sha256,status,finals,stories,team_stories")
for await (const row of createInterface({input:process.stdin})) {
  const night = JSON.parse(row)
  const issue = readPublished(JSON.parse(issues[dates.size]), "nba")
  assert.equal(issue.gameDate, night.day)
  assert(issue.reconstructed && !dates.has(issue.edition))
  dates.add(issue.edition)
  if (issue.status === "complete") {
    complete++
    assert(night.confirmed && night.games.length)
    assert.equal(issue.finals.length, night.games.length)
    for (const game of night.games) {
      assert(game.ready && game.id.startsWith("002"))
      for (const side of ["home","away"]) {
        const rows = game.players.filter(p => p.teamId === game[side+"Id"])
        assert(rows.length >= 5 && rows.every(p => p.minutes > 0 && p.advanced))
        assert.equal(rows.reduce((n,p) => n+p.points,0), game[side])
      }
    }
    if (issue.stories.length) leads++
    for (const story of [...issue.stories, ...issue.teamStories]) {
      stories++
      const game = night.games.find(g => g.id === story.gameId)
      assert(game && story.sources[0].includes("Moore"))
      if (story.playerId) {
        const p = game.players.find(p => p.playerId === story.playerId && p.teamId === story.teamId)
        assert.equal(p.name, story.playerName)
        assert.equal(p.points, Number(story.figure.value))
        assert.equal(story.split[0].value + story.split[1].value, p.teamId === game.homeId ? game.home : game.away)
      }
    }
  } else {
    assert(!issue.stories.length && !issue.teamStories && !issue.finals.length)
  }
  console.log([issue.edition,night.day,createHash("sha256").update(row).digest("hex"),issue.status,
    issue.finals.length,issue.stories.length,issue.teamStories?.length ?? 0].join(","))
}
assert.equal(dates.size,issues.length)
console.error({dates:dates.size,complete,leads,stories})
