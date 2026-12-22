import assert from "node:assert/strict"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { StaticRouter } from "react-router-dom/server.js"
import { createServer } from "vite"
import { quiet, outage } from "./slates/examples.ts"
import { readDaily } from "../src/api/daily.ts"

async function setup(t) {
  const vite = await createServer({
    configFile: false, envFile: false, esbuild: { jsx: "automatic" },
    server: { middlewareMode: true, ws: false, hmr: false, watch: null },
    optimizeDeps: { noDiscovery: true },
  })
  t.after(() => vite.close())
  return vite
}

test("only a confirmed empty schedule supports a day off", async t => {
  const vite = await setup(t)
  const { DailyView } = await vite.ssrLoadModule("/src/pages/DailyFixtureView.tsx")
  function render(paper) {
    assert.throws(() => readDaily(paper, false, paper.edition))
    const html = renderToStaticMarkup(createElement(StaticRouter, { location: "/daily" },
      createElement(DailyView, { demo: true, paper, message: "" })))
    assert.match(html, /Fictional demo · Reconstructed/)
    assert.ok(html.includes(" / " + paper.edition))
    assert.doesNotMatch(html, /Final scores|Behind the headline|<ul/)
    return html
  }

  const dayOff = render(quiet)
  assert.match(dayOff, /No NBA games were scheduled for 2024-02-29/)
  assert.match(dayOff, /href="\/history"/)
  assert.doesNotMatch(dayOff, /unavailable/i)
  for (const paper of [outage, { ...quiet, schedule: "unconfirmed" }]) {
    const html = render(paper)
    assert.match(html, /Schedule unavailable/)
    assert.ok(html.includes("could not verify the NBA schedule for " + paper.gameDate))
    assert.doesNotMatch(html, /No NBA games|Quiet day/i)
  }
  const limited = renderToStaticMarkup(createElement(StaticRouter, { location: "/daily" },
    createElement(DailyView, { demo: true, paper: {
      edition: quiet.edition, gameDate: quiet.gameDate, lead: null,
      reason: "Missing player row", results: ["OAK 98 · FOX 102"],
    }, message: "" })))
  assert.match(limited, /Limited edition.*Missing player row.*Final scores.*OAK 98 · FOX 102/)
})

test("edition navigation follows the URL and clears unsupported issues", async t => {
  const vite = await setup(t)
  const { SlateReader } = await vite.ssrLoadModule("/tests/slates/SlateReader.tsx")
  function render(search) {
    return renderToStaticMarkup(createElement(StaticRouter, { location: "/tests/slates/" + search },
      createElement(SlateReader)))
  }
  function assertNoGames(html) {
    assert.doesNotMatch(html, />Read<|<dialog|Final scores|OAK 98|PINE 107|BAY 91|Today’s games|Harbor Arena|Summit Center/)
    assert.doesNotMatch(html, /Featured matchup|Both teams lost|Both teams won/)
    assert.doesNotMatch(html, /In brief|Pine pulls away|Ash rallies|closing run|trailed by six|Score checkpoints|PINE 95|BAY 75/)
  }
  const first = render("")
  assertNoGames(first)
  assert.match(first, /type="date"[^>]*value="2024-03-01"/)
  assert.match(first, /Fictional demo · Reconstructed/)
  assert.match(first, /href="\?date=2024-02-28">Previous/)
  const saved = render("?date=2024-02-28")
  assert.match(saved, /disabled="">Previous/)
  assert.match(saved, /href="\?date=2024-03-01">Next/)
  assert.match(saved, /Fictional demo · Published.*Rivers scores 53.*OAK 98 · FOX 102/)
  assert.doesNotMatch(saved, /Reconstructed|Fox wins by four/)
  assert.match(saved, /Correction.*2024-02-28T09:15:00-06:00.*February 28, 2024.*9:15\sAM CT/)
  assert.match(saved, /free throw.*Rivers from 54 to 53.*teammates from 48 to 49/)
  assert.match(saved, /53 points by the featured player \+ 49 by teammates = 102 team points/)
  assert.doesNotMatch(saved, /Rivers scores 54/)
  const link = saved.match(/href="([^"]+)">View original issue/)
  assert.ok(link)
  const original = render(link[1].replaceAll("&amp;", "&"))
  for (const html of [saved, original]) {
    const strip = html.match(/Final scores · 2024-02-27<\/h2>.*?<ul[^>]*>(.*?)<\/ul>/)
    assert.ok(strip)
    const briefs = html.match(/In brief<\/h2>(.*?)<\/section>/)
    assert.ok(briefs)
    const articles = Array.from(briefs[1].matchAll(/<article[^>]*>(.*?)<\/article>/g), m => m[1])
    assert.equal(articles.length, 2)
    function checkBrief(article, copy, checkpoint, interval, scores) {
      const [body, evidence] = article.split("<details")
      assert.equal(body.replace(/<[^>]+>/g, " ").trim().replace(/ +/g, " "), copy)
      assert.match(evidence, /^[^>]*><summary[^>]*>Score checkpoints<\/summary>/)
      const [a, startA, addedA, b, startB, addedB] = scores
      const final = `${a} ${startA + addedA} · ${b} ${startB + addedB}`
      assert.ok(strip[1].includes(`>${final}</button>`))
      assert.deepEqual(Array.from(evidence.matchAll(/<li>(.*?)<\/li>/g), m => m[1]), [
        `${checkpoint} · ${a} ${startA} · ${b} ${startB}`,
        `${interval} · ${a} ${addedA} · ${b} ${addedB}`,
        `Final · ${final}`,
      ])
    }
    checkBrief(articles[0], "Pine pulls away PINE 107 · ELK 99 Pine broke a 95–95 tie with a 12–4 closing run.",
      "4:00 left in the fourth", "Last four minutes", ["PINE", 95, 12, "ELK", 95, 4])
    checkBrief(articles[1], "Ash rallies past Bay BAY 91 · ASH 96 Ash trailed by six entering the fourth quarter.",
      "After three quarters", "Fourth quarter", ["BAY", 75, 16, "ASH", 75 - 6, 27])
    assert.match(html, /Today’s games · 2024-02-28.*ELK at BAY.*5:30\sPM CT.*Harbor Arena.*FOX at PINE.*8:00\sPM CT.*Summit Center/)
    const slate = html.match(/Today’s games · 2024-02-28<\/h2>(.*?)<\/section>/)[1]
    const games = Array.from(slate.matchAll(/<li[^>]*>(.*?)<\/li>/g),
      m => m[1].replace(/<[^>]+>/g, " ").trim().replace(/\s+/g, " "))
    assert.deepEqual(games, [
      "ELK at BAY · 5:30 PM CT · Harbor Arena Both teams lost last night. Elk gave up a 12–4 closing run, and Bay let a six-point lead slip away in the fourth.",
      "Featured matchup FOX at PINE · 8:00 PM CT · Summit Center Both teams won last night. Fox edged Oak by four, while Pine scored 12 of the last 16 points against Elk.",
    ])
    const results = Array.from(strip[1].matchAll(/<button[^>]*aria-haspopup="dialog"[^>]*>(.*?)<\/button>\s*<dialog[^>]*>(.*?)<\/dialog>/g))
    assert.deepEqual(results.map(m => m[1]),
      ["OAK 98 · FOX 102", "PINE 107 · ELK 99", "BAY 91 · ASH 96"])
    const points = html === saved ? 53 : 54
    const article = html.match(/aria-haspopup="dialog"[^>]*>Read<\/button>\s*<dialog[^>]*>(.*?)<\/dialog>/)
    assert.ok(article, "Read opens the lead article")
    assert.match(article[1], new RegExp(`Rivers scores ${points}.*OAK 98 · FOX 102.*Rivers scored ${points}.*teammates added ${102 - points}.*${2 * points - 102} more points`))
    assert.match(article[1], /Fictional.*2024-02-27.*sample-0227/)
    assert.match(article[1], /method="dialog".*>Back to issue<\/button>/)
    const evidence = [
      new RegExp(`Rivers scores ${points}.*${points} by Rivers.*${102 - points} by teammates`),
      /Pine pulls away.*PINE 95 · ELK 95.*PINE 12 · ELK 4/,
      /Ash rallies past Bay.*BAY 75 · ASH 69.*BAY 16 · ASH 27/,
    ]
    results.forEach(([, score, dialog], index) => {
      assert.ok(dialog.includes(score))
      assert.match(dialog, evidence[index])
      assert.match(dialog, /method="dialog".*>Close<\/button>/)
    })
  }
  assert.match(original, /Original issue.*href="\?date=2024-02-28">View corrected issue/)
  assert.match(original, /Published.*Rivers scores 54.*OAK 98 · FOX 102/)
  assert.match(original, /54 points by the featured player \+ 48 by teammates = 102 team points/)
  assert.doesNotMatch(original, /Reconstructed|Fox wins|Rivers scores 53|free throw/)
  assert.match(original, /href="\?date=2024-03-01">Next/)
  for (const query of ["2024-03-01&revision=1", "2024-02-28&revision=3", "2024-02-28&revision=1&revision=2"]) {
    const unavailable = render("?date=" + query)
    assertNoGames(unavailable)
    assert.match(unavailable, /No sample revision/)
    assert.doesNotMatch(unavailable, /Rivers|Fox wins|Quiet day|Correction/)
  }
  assert.match(first, /href="\?date=2024-03-02">Next/)
  const last = render("?date=2024-03-02")
  assertNoGames(last)
  assert.equal(last, render("?outage"))
  assert.match(last, /Schedule unavailable/)
  assert.match(last, /href="\?date=2024-03-01">Previous/)
  assert.match(last, /disabled="">Next/)
  assert.equal(render("?date=2024-03-01&outage"), first)
  for (const date of ["2024-02-29", "2024-03-03", "", "invalid", "2024-03-01&date=2024-03-02"]) {
    const html = render("?date=" + date)
    assertNoGames(html)
    assert.match(html, /No sample edition/)
    assert.doesNotMatch(html, /Quiet day|Schedule unavailable|Reconstructed|Published|Rivers|Fox wins/)
    const neighbor = date === "2024-02-29" ? quiet.edition
      : date === "2024-03-03" || date === "invalid" ? outage.edition : "2024-02-28"
    assert.ok(html.includes('href="?date=' + neighbor + '"'))
  }
})
