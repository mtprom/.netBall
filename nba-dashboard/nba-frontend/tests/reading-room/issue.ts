import type { Issue } from "../../src/ReadingRoom"

const scoring = { player: "Sam Rivers", team: "Fox", points: 54, total: 102 }
const { player, team, points, total } = scoring

const foxOak = { id: "fox-oak", result: "Fox 102, Oak 98" }
const elmBay = { id: "elm-bay", result: "Elm 116, Bay 107" }
const ashGrove = { id: "ash-grove", result: "Ash 124, Grove 118" }
const pineLake = { id: "pine-lake", result: "Pine 105, Lake 94" }
const harborRidge = { id: "harbor-ridge", result: "Harbor 109, Ridge 100" }
const duneMarsh = { id: "dune-marsh", result: "Dune 93, Marsh 92" }

// Frozen in editorial order. Only the first ten went to the editor.
export const issue: Issue = {
  date: "2024-03-01",
  articles: [
    {
      id: "rivers", decision: "qualified", game: foxOak,
      evidence: {
        label: "How Fox scored",
        scoring,
        figures: [
          `${team} · ${total} points`,
          `${player} · ${points} points`,
          `${team} teammates · ${total} − ${points} = ${total - points} points`,
        ],
        source: "Fictional Fox–Oak box score, March 1, 2024",
      },
      headline: "Rivers outscores the rest of Fox",
      body: "Sam Rivers scored 54 of Fox’s 102 points against Oak. His teammates combined for 48 in a game Fox won by four.",
    },
    {
      id: "reed", decision: "qualified", game: foxOak,
      headline: "Reed hits nine threes in a losing effort",
      body: "Oak kept pace with Fox behind Eli Reed, who made six threes before halftime and three more in the fourth. Oak fell 102–98.",
    },
    {
      id: "elm", decision: "qualified", game: elmBay,
      headline: "Elm turns a seven-point deficit into a nine-point win",
      body: "Bay led 85–78 after three quarters. Elm held Bay to 22 points in the fourth and scored 38 to finish ahead 116–107.",
    },
    {
      id: "cross", decision: "qualified", game: elmBay,
      headline: "Cross takes over the boards for Elm",
      body: "Milo Cross matched Bay’s starting five with 18 rebounds. Seven came on the offensive end, including four during Elm’s fourth-quarter rally.",
    },
    {
      id: "ash", decision: "qualified", game: ashGrove,
      headline: "Ash survives two overtimes",
      body: "Tied at 99 after regulation and 110 after the first overtime, Ash finally broke away from Grove with eight straight points to open the second. Ash won 124–118.",
    },
    {
      id: "west", decision: "qualified", game: ashGrove,
      headline: "West plays 56 minutes for Grove",
      body: "Jules West sat for just two minutes against Ash. He played all ten minutes of overtime and finished with 32 points and 12 assists.",
    },
    {
      id: "pine", decision: "qualified", game: pineLake,
      headline: "Pine wins its sixth straight on the road",
      body: "A 14–2 run after halftime put Pine ahead for good at Lake. The 105–94 victory was Pine’s first double-digit win of the trip.",
    },
    {
      id: "cole", decision: "qualified", game: pineLake,
      headline: "Cole hands out 17 assists without a turnover",
      body: "Pine made 40 baskets at Lake. Ren Cole set up 17 of them, including all six field goals in Pine’s decisive third-quarter run.",
    },
    {
      id: "harbor", decision: "qualified", game: harborRidge,
      headline: "Harbor wins at the line",
      body: "Harbor and Ridge each scored 88 points from the floor. Harbor made 21 free throws to Ridge’s 12 and took the game 109–100.",
    },
    {
      id: "dune", decision: "qualified", game: duneMarsh,
      headline: "A late block saves Dune by one",
      body: "Marsh had the last shot with Dune ahead 93–92. Kai Moss blocked a layup at the buzzer for his fifth rejection of the night.",
    },
    {
      id: "vale", decision: "qualified", game: duneMarsh,
      headline: "Vale lifts Dune off the bench",
      body: "Dune’s reserves scored 30 points in the one-point win over Marsh. Theo Vale supplied 24 of them, twice as many as he scored in his previous game.",
    },
    {
      id: "marsh", decision: "below-threshold", game: duneMarsh,
      headline: "Marsh starts slowly",
      body: "Marsh missed its first two shots before making the third.",
    },
  ],
}
