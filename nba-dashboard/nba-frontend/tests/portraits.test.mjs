import assert from "node:assert/strict"
import { readdirSync, readFileSync, statSync } from "node:fs"
import { test } from "node:test"
import { createElement } from "react"
import { renderToStaticMarkup } from "react-dom/server"
import { createServer } from "vite"
import { fileURLToPath } from "node:url"

const root = fileURLToPath(new URL("../", import.meta.url))
const vite = await createServer({
  root, configFile: false, envFile: false, esbuild: { jsx: "automatic" }, resolve: { alias: { "@": `${root}src` } },
  server: { middlewareMode: true, ws: false, hmr: false, watch: null }, optimizeDeps: { noDiscovery: true },
})
const { portraitOf } = await vite.ssrLoadModule("/src/data/portraits.ts")
const { jerseyName, jerseyLetters } = await vite.ssrLoadModule("/src/lib/jersey.ts")
const { default: Jersey } = await vite.ssrLoadModule("/src/components/paper/Jersey.tsx")
const { default: PlayerArt, ArtCredit } = await vite.ssrLoadModule("/src/components/compare/PlayerArt.tsx")
await vite.close()

const folder = new URL("../src/assets/portraits/", import.meta.url)
const records = JSON.parse(readFileSync(new URL("../src/data/portraits.json", import.meta.url), "utf8"))
const pictures = readdirSync(folder).filter(file => /^\d+\.webp$/.test(file)).map(file => file.replace(".webp", ""))

test("every portrait has a credit and every credit has a portrait", () => {
  assert.deepEqual(pictures.sort(), Object.keys(records).sort())
  for (const [id, record] of Object.entries(records)) {
    assert.ok(record.name && record.author, id)
    assert.match(record.licence, /^(CC BY(-SA)? \d\.\d|CC0 1\.0|Public domain)$/, id)
    assert.match(record.sourceUrl, /^https:\/\/commons\.wikimedia\.org\/wiki\/File:/, id)
    if (record.licence.startsWith("CC")) assert.match(record.licenceUrl, /^https:\/\/creativecommons\.org\//, id)
  }
})

test("portraits stay light enough for a phone", () => {
  const sizes = pictures.map(id => statSync(new URL(`${id}.webp`, folder)).size)
  assert.ok(Math.max(...sizes) < 125_000)
  assert.ok(sizes.reduce((a, b) => a + b, 0) / sizes.length < 80_000)
})

test("a player without a portrait gets none", () => {
  assert.equal(portraitOf(9000001), null)
  assert.equal(portraitOf(Number(pictures[0])).name, records[pictures[0]].name)
})

test("the jersey carries the whole surname and fits long ones", () => {
  assert.equal(jerseyName("Nikola Jokić"), "JOKIĆ")
  assert.equal(jerseyName("Jaren Jackson Jr."), "JACKSON JR.")
  assert.equal(jerseyName("Nene"), "NENE")
  assert.equal(jerseyLetters("LAKE"), 66)
  assert.ok(jerseyLetters("FEATHERSTONE-OKONKWO") < 30)
})

test("a blank number is left off the jersey, and zero is not blank", () => {
  const draw = number => renderToStaticMarkup(createElement(Jersey, { name: "Sam Lake", number, ground: "#201e19", shade: "light" }))
  const texts = number => (draw(number).match(/<text/g) ?? []).length
  assert.deepEqual([texts(""), texts(" "), texts(null), texts("0"), texts("00")], [2, 2, 2, 4, 4])
  assert.match(draw("00"), />00</)
})

test("the page shows the portrait with its credit, or a jersey that says why", () => {
  const player = { playerId: 1, playerName: "Sam Lake", jerseyNumber: "7", currentTeamId: null, isActive: false }
  const art = portrait => renderToStaticMarkup(createElement(PlayerArt, { player, portrait, onLost() {} }))
  const credit = portrait => renderToStaticMarkup(createElement(ArtCredit, { portrait }))
  const photo = { name: "Sam Lake", author: "A. Reader", year: 2024, licence: "CC BY 2.0", licenceUrl: "https://creativecommons.org/licenses/by/2.0/", sourceUrl: "https://commons.wikimedia.org/wiki/File:X.jpg", image: "/x.webp" }
  assert.match(art(photo), /alt="Portrait of Sam Lake".*Inactive/)
  assert.match(art(null), />LAKE<.*Inactive/)
  assert.doesNotMatch(art(undefined), /<img|LAKE/)
  assert.match(credit(photo), /Photo \(2024\): A\. Reader.*licenses\/by\/2\.0.*CC BY 2\.0/)
  assert.match(credit(null), /No photo yet/)
  assert.doesNotMatch(credit({ ...photo, licence: "Public domain", licenceUrl: null }), /creativecommons/)
})
