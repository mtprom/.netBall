using System.Globalization;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// A story with its strength from 0 to 100, on the same scale as SeasonStory.Score. Family groups
// angles that read alike, so the front page can avoid printing three of a kind.
public sealed record NightStory(decimal Score, Story Story);

// Twenty kinds of story beyond scoring highs and slumps. Each rule is fixed. Its starting score comes
// from how often it happened across the 233 game nights from October 2025 through January 1, 2027,
// so a rarer kind starts higher, and a bigger example of it scores more.
// The log holds only regular-season games, so a run, a last meeting or a last appearance always says so.
public static class NightStories
{
    private const int UnmatchedAfterDays = 21; // Early in a season almost any line is the best so far.
    private const int ReunionGames = 41;       // Half a season makes a team an old team.

    public static IEnumerable<NightStory> Find(IReadOnlyList<Game> games, NightFacts facts, IReadOnlySet<(string GameId, int TeamId)> disputed)
    {
        foreach (var game in games.OrderBy(g => g.Id, StringComparer.Ordinal))
        {
            if (disputed.Contains((game.Id, game.HomeTeamId)) || disputed.Contains((game.Id, game.VisitorTeamId))) continue;
            var night = new Night(game, facts);
            foreach (var story in night.Players().Concat(night.Teams())) yield return story with { Score = Math.Min(story.Score, 99) };
        }
    }

    private sealed class Night(Game game, NightFacts facts)
    {
        // Players who entered, whose whole line tonight is the same in the season log.
        private readonly PlayerGameStats[] rows = game.PlayerGameStats.Where(p => p.Minutes > 0 && StoryArticle.Name(p).Length > 0 &&
            facts.Players[p.PlayerId].LastOrDefault() is { } line && line.GameId == game.Id && NightFacts.Same(line, p) && line is { Rebounds: not null, Assists: not null })
            .OrderBy(p => p.PlayerId).ToArray();
        // Every player of both teams has a full line that checks out, which a best-of-the-game claim needs.
        private bool Whole => rows.Length == game.PlayerGameStats.Count(p => p.Minutes > 0) && rows.All(p => Line(p).Detail != null);

        private PlayerLine Line(PlayerGameStats p) => facts.Players[p.PlayerId].Last();
        private PlayerLine[] Before(PlayerGameStats p) => facts.Players[p.PlayerId].SkipLast(1).ToArray();
        private (Team Own, Team Other) Sides(int team) => team == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        private string The(int team) => Sides(team) is var (own, other) ? LastTime.The(own, other) : "";
        private int Other(int team) => team == game.HomeTeamId ? game.VisitorTeamId : game.HomeTeamId;
        private int Margin(int team) => StoryArticle.Points(game, team) - StoryArticle.Points(game, Other(team));

        public IEnumerable<NightStory> Players()
        {
            foreach (var p in rows)
            {
                var (name, line, before) = (StoryArticle.Name(p), Line(p), Before(p));
                var whole = line.Detail != null;
                var (pts, reb, ast, stl, blk) = (p.Points, p.Rebounds, p.Assists, p.Steals, p.Blocks);

                // A line nobody in the league has matched this season.
                if (pts >= 20 && reb >= 8 && ast >= 8 && facts.LeagueProven && facts.Season.All(l => l is { Rebounds: not null, Assists: not null }) &&
                    facts.Opened.AddDays(UnmatchedAfterDays) <= facts.Day &&
                    facts.Season.Count(l => l.Points >= pts && l.Rebounds >= reb && l.Assists >= ast) == 1)
                    yield return Player(p, "unmatched", 72 + (pts - 20) * .5m,
                        $"Nobody else has matched {name}’s {pts} points, {reb} rebounds and {ast} assists in a regular-season game this season",
                        $"Every other regular-season game by every player this season fell short of at least one of those three totals.", null, BoxLine(p));

                string[] tens = [.. Tens((pts, "point"), (reb, "rebound"), (ast, "assist"), (stl, "steal"), (blk, "block"))];
                if (tens.Length >= 3 && (whole || stl < 10 && blk < 10))
                    yield return Player(p, "triple-double", 50 + (pts - 10) * .5m + Math.Max(0, reb - 10) + Math.Max(0, ast - 10) + (tens.Length > 3 ? 40 : 0),
                        $"{name} had a {(tens.Length > 3 ? "quadruple" : "triple")}-double with {List(tens)}",
                        before.All(l => l.Detail != null && l.Assists != null && l.Rebounds != null)
                            ? $"It was {name}’s {Ordinal(1 + before.Count(l => new[] { l.Points, l.Rebounds!.Value, l.Assists!.Value, l.Detail!.Steals, l.Detail.Blocks }.Count(n => n >= 10) >= 3))} triple-double of the season." : null,
                        null, BoxLine(p));
                else if (pts >= 20 && tens.Length == 2 && (reb == 9 || ast == 9) && Math.Min(reb, ast) >= 9)
                    yield return Player(p, "one-short", 52 + (pts - 20) * .5m + Math.Max(reb, ast) - 10,
                        $"{name} finished one {(reb == 9 ? "rebound" : "assist")} short of a triple-double",
                        $"{name} had {pts} points, {reb} rebounds and {ast} assists.", null, BoxLine(p));

                if (reb >= 20) yield return Player(p, "glass", 55 + (reb - 20) * 3 + Best(l => l.Rebounds, reb), $"{name} pulled down {reb} rebounds",
                    Most(l => l.Rebounds, reb, "rebounds"), new($"{reb}", "Rebounds"), BoxLine(p));
                if (ast >= 15) yield return Player(p, "passing", 55 + (ast - 15) * 4 + Best(l => l.Assists, ast), $"{name} handed out {ast} assists",
                    Most(l => l.Assists, ast, "assists"), new($"{ast}", "Assists"), BoxLine(p));

                if (before.Length > 0)
                {
                    var days = line.Date.DayNumber - before[^1].Date.DayNumber;
                    if (days >= 28 && pts >= 20)
                        yield return Player(p, "return", 60 + (days - 28) / 7m * 2 + pts - 20, $"{name} scored {pts} in a first regular-season game in {days} days",
                            $"The last one was on {StoryArticle.Day(before[^1].Date)}.", null, Recent(p));
                    if (LongRun(before.Append(line).ToArray()) is { } run)
                    {
                        // A run that began on opening night may really be longer, so it is told as the whole season so far.
                        var all = run.Count == before.Length + 1;
                        yield return Player(p, "long-run", run.Score,
                            all ? $"{name} {run.Words} every regular-season game played this season, {run.Count} in all" : $"{name} {run.Words} {run.Count} straight regular-season games",
                            all ? $"{name} first played this season on {StoryArticle.Day(run.From)}."
                                : $"The run covers every regular-season game {name} has played since {StoryArticle.Day(run.From)}.",
                            new($"{run.Count}", all ? "Games this season" : "Straight games"), Recent(p));
                    }
                }
                if (pts >= 20 && Reunion(p) is { } left)
                    yield return Player(p, "old-team", 66 + pts - 20, $"{name} scored {pts} in a first regular-season game against {The(Other(p.TeamId))} since leaving",
                        $"{name} last played a regular-season game for {The(Other(p.TeamId))} on {StoryArticle.Day(left)}.", null, BoxLine(p));

                if (!whole) continue;
                if (stl + blk >= 7)
                {
                    var (stat, noun) = blk == 0 ? ((Func<PlayerLine, int?>)(l => l.Detail?.Steals), "steals")
                        : stl == 0 ? (l => l.Detail?.Blocks, "blocks") : (l => l.Detail?.Steals + l.Detail?.Blocks, "steals and blocks combined");
                    yield return Player(p, "defense", 52 + (stl + blk - 7) * 8 + Best(stat, stl + blk),
                        $"{name} had {List([.. Some((stl, "steal"), (blk, "block"))])}", Most(stat, stl + blk, noun),
                        new($"{stl + blk}", stl == 0 ? "Blocks" : blk == 0 ? "Steals" : "Steals and blocks"), BoxLine(p));
                }
                if (p.ThreePointersMade >= 8)
                    yield return Player(p, "threes", 56 + (p.ThreePointersMade - 8) * 6 + Best(l => l.Detail?.Threes, p.ThreePointersMade),
                        $"{name} made {p.ThreePointersMade} threes", Most(l => l.Detail?.Threes, p.ThreePointersMade, "threes"), new($"{p.ThreePointersMade}", "Threes made"), BoxLine(p));
                if (p.FieldGoalsMade >= 8 && p.FieldGoalsMade == p.FieldGoalsAttempted)
                    yield return Player(p, "perfect", 62 + (p.FieldGoalsMade - 8) * 4, $"{name} took {p.FieldGoalsMade} shots and made them all",
                        $"{name} finished with {pts} points.", new($"{p.FieldGoalsMade}–{p.FieldGoalsMade}", "Shots made and taken"), BoxLine(p));
                if (pts >= 20 && p.Minutes < 20)
                    yield return Player(p, "quick", 54 + (pts - 20) * 2, $"{name} scored {pts} in less than 20 minutes",
                        $"{name} made {p.FieldGoalsMade} of {p.FieldGoalsAttempted} shots.", null, BoxLine(p));
                if (!Whole) continue;
                if (pts >= 20 && p.StartPosition == "" && Starters(game.HomeTeamId) == 5 && Starters(game.VisitorTeamId) == 5 && rows.Count(r => r.Points >= pts) == 1)
                    yield return Player(p, "bench", 48 + (pts - 20) * 1.5m, $"{name} came off the bench and outscored everyone with {pts}",
                        $"No starter on either team scored more than {rows.Where(r => r.StartPosition != "").Max(r => r.Points)}.", null, BoxLine(p));
                if (pts <= 5 && p.PlusMinus >= 20 && Margin(p.TeamId) > 0 && p.PlusMinus == rows.Max(r => r.PlusMinus) && rows.All(r => Line(r).Detail!.PlusMinus == r.PlusMinus))
                    yield return Player(p, "quiet-star", 52 + (p.PlusMinus - 20) * 1.5m,
                        $"{name} {(pts == 0 ? "went scoreless" : $"scored {pts}")}, and {The(p.TeamId)} won those minutes by {p.PlusMinus}",
                        $"Nobody in the game had a better plus-minus, the scoring margin while a player is on the court.", new($"+{p.PlusMinus}", "Plus-minus"), BoxLine(p));
            }

            var home = Top(game.HomeTeamId);
            var away = Top(game.VisitorTeamId);
            if (home is { Points: >= 35 } && away is { Points: >= 35 })
            {
                var (first, second) = home.Points >= away.Points ? (home, away) : (away, home);
                yield return Player(first, "duel", 64 + first.Points + second.Points - 70, $"{StoryArticle.Name(first)} scored {first.Points} against {StoryArticle.Name(second)}’s {second.Points}",
                    null, null, new("The two scorers", $"From the {StoryArticle.Day(facts.Day)} box score.", Columns, [Cells(first), Cells(second)], 2));
            }
        }

        public IEnumerable<NightStory> Teams()
        {
            foreach (var team in new[] { game.HomeTeamId, game.VisitorTeamId })
            {
                var all = facts.Teams[team].ToArray();
                if (all.LastOrDefault() is not { } tonight || tonight.GameId != game.Id) continue;
                var (them, name, rival) = (Other(team), The(team), The(Other(team)));
                var title = Capital(name);
                var before = all.SkipLast(1).ToArray();
                int Run(TeamNight[] games) => games.Length == 0 ? 0 : games.Reverse().TakeWhile(g => g.Won == games[^1].Won).Count();
                var (run, ended) = (Run(all), Run(before));
                // A run that began on opening night may really be longer, so it is told as the start of a season.

                if (tonight.Won && (run == 7 || run >= 10 && run % 2 == 0))
                    yield return Side(team, "team-run", 55 + (run - 7) * 4, run == all.Length ? $"{title} opened the season with {run} straight wins" : $"{title} won {(run == 18 ? "an" : "a")} {Ordinal(run)} straight regular-season game",
                        $"The run began on {StoryArticle.Day(all[^run].Date)}.", new($"{run}", "Straight wins"), Results(all, $"{Possessive(title)} latest games"));
                if (!tonight.Won && run >= 8 && run % 2 == 0)
                    yield return Side(team, "team-skid", 50 + (run - 8) * 3, run == all.Length ? $"{title} opened the season with {run} straight losses" : $"{title} lost {(run is 8 or 18 ? "an" : "a")} {Ordinal(run)} straight regular-season game",
                        before.LastOrDefault(g => g.Won) is { } win ? $"The last regular-season win was on {StoryArticle.Day(win.Date)}." : null, new($"{run}", "Straight losses"), Results(all, $"{Possessive(title)} latest games"));
                if (tonight.Won && ended >= 6 && !before[^1].Won)
                    yield return Side(team, "snapped", 56 + (ended - 6) * 3, ended == before.Length ? $"{title} won after opening the season with {ended} straight losses" : $"{title} won after {ended} straight regular-season losses",
                        null, new($"{ended}", "Losses before the win"), Results(all, $"{Possessive(title)} latest games"));

                var rivals = facts.Teams[them].ToArray();
                if (tonight.Won && rivals.LastOrDefault()?.GameId == game.Id)
                {
                    var theirs = rivals.SkipLast(1).ToArray();
                    if (Run(theirs) is >= 6 and var streak && theirs[^1].Won)
                        yield return Side(team, "snapped", 62 + (streak - 6) * 5, streak == theirs.Length ? $"{title} beat {rival}, who had opened the season with {streak} straight wins" : $"{title} ended {Possessive(rival)} run of {streak} straight regular-season wins",
                            null, new($"{streak}", "Wins before the loss"), Results(rivals, $"{Capital(Possessive(rival))} latest games"));
                    if (before.Length >= 15 && theirs.Length >= 15)
                    {
                        static decimal Share(TeamNight[] games) => (decimal)games.Count(g => g.Won) / games.Length;
                        static string Record(TeamNight[] games) => $"{games.Count(g => g.Won)}–{games.Count(g => !g.Won)}";
                        var gap = Share(theirs) - Share(before);
                        if (gap >= .4m)
                            yield return Side(team, "upset", 66 + (gap - .4m) * 80, $"{title}, {Record(before)} before the game, beat {rival}, who were {Record(theirs)}",
                                null, null, new("Records before the game", "This regular season.", ["Team", "Record"], [[title, Record(before)], [Capital(rival), Record(theirs)]], 1));
                    }
                }
                if (!tonight.Won) continue;

                var season = before.Where(g => g.Opponent == them).ToArray();
                if (season.LastOrDefault() is { } last && last.Margin <= -15 && tonight.Margin - last.Margin >= 40)
                    yield return Side(team, "reversal", 62 + tonight.Margin - last.Margin - 40, $"{title} lost to {rival} by {-last.Margin}, then won the next regular-season meeting by {tonight.Margin}",
                        $"The earlier game was on {StoryArticle.Day(last.Date)}.", new($"{tonight.Margin - last.Margin}", "Point swing"), Meetings([last, tonight], rival));

                var meetings = facts.PastTeams[team].Where(g => g.Opponent == them).Concat(season).ToArray();
                var losses = meetings.Reverse().TakeWhile(g => !g.Won).Count();
                // Without the earlier win in hand, the losing run could be longer than it looks.
                if (losses >= 8 && losses < meetings.Length)
                    yield return Side(team, "jinx", 60 + (losses - 8) * 3, $"{title} beat {rival} after {losses} straight regular-season losses to them",
                        $"The last regular-season win over {rival} was on {StoryArticle.Day(meetings[^(losses + 1)].Date)}.", new($"{losses}", "Straight losses to them"), Meetings([.. meetings.TakeLast(5), tonight], rival));

                if (Whole)
                {
                    int Sum(int side, Func<PlayerGameStats, int> stat) => game.PlayerGameStats.Where(p => p.TeamId == side).Sum(stat);
                    var (made, allowed) = (Sum(team, p => p.FieldGoalsMade), Sum(them, p => p.FieldGoalsMade));
                    var (threes, threesAllowed) = (Sum(team, p => p.ThreePointersMade), Sum(them, p => p.ThreePointersMade));
                    var (free, freeAllowed) = (Sum(team, p => p.FreeThrowsMade), Sum(them, p => p.FreeThrowsMade));
                    if (allowed - made >= 7)
                        yield return Side(team, "fewer-baskets", 64 + (allowed - made - 7) * 4, $"{title} beat {rival} while making {allowed - made} fewer shots",
                            $"The difference came from {List([.. More(threes - threesAllowed, "three"), .. More(free - freeAllowed, "free throw")])}.",
                            new($"{made}–{allowed}", "Shots made"), new("How each team scored", "Made shots of each kind, from both box scores.", ["Team", "Shots", "Threes", "Free throws", "PTS"],
                                [[title, made, threes, free, tonight.Points], [Capital(rival), allowed, threesAllowed, freeAllowed, tonight.OpponentPoints]], 1));
                }
            }
        }

        private NightStory Player(PlayerGameStats p, string angle, decimal score, string headline, string? detail, StoryFigure? figure, StoryEvidence evidence) =>
            new(score, new(game.Id, angle, headline, MorningPaper.Line(game), (int)score, p.PlayerId, p.Points, null, p.TeamId, StoryArticle.Name(p),
                Article: Article(p.TeamId, detail, evidence), Figure: figure));

        private NightStory Side(int team, string angle, decimal score, string headline, string? detail, StoryFigure? figure, StoryEvidence evidence) =>
            new(score, new(game.Id, angle, headline, MorningPaper.Line(game), (int)score, TeamId: team, Article: Article(team, detail, evidence), Figure: figure));

        private StoryArticle Article(int team, string? detail, StoryEvidence evidence)
        {
            var plain = StoryArticle.FromBox(game, null);
            return plain with { Place = Sides(team).Own.City, Summary = detail == null ? plain.Summary : $"{detail} {plain.Summary}", Evidence = evidence, SeasonChecked = true };
        }

        private int Starters(int team) => rows.Count(r => r.TeamId == team && r.StartPosition != "");

        // The team's only leading scorer, if his line checks out.
        private PlayerGameStats? Top(int team)
        {
            var own = game.PlayerGameStats.Where(p => p.TeamId == team).OrderByDescending(p => p.Points).ThenBy(p => p.PlayerId).First();
            return rows.Contains(own) ? own : null;
        }

        // Ten more when nobody has had as many in a game all season, with the sentence that says so.
        private bool IsMost(Func<PlayerLine, int?> stat, int value) => facts.LeagueProven && facts.Opened.AddDays(UnmatchedAfterDays) <= facts.Day &&
            facts.Season.All(l => stat(l) != null) && facts.Season.Count(l => stat(l) >= value) == 1;
        private int Best(Func<PlayerLine, int?> stat, int value) => IsMost(stat, value) ? 10 : 0;
        private string? Most(Func<PlayerLine, int?> stat, int value, string noun) =>
            IsMost(stat, value) ? $"It was the most {noun} by anyone in a regular-season game this season." : null;

        // The last day a player appeared for tonight's opponent, when this is his first game against them since.
        private DateOnly? Reunion(PlayerGameStats p)
        {
            var career = facts.PastPlayers[p.PlayerId].Concat(Before(p)).ToArray();
            var old = Other(p.TeamId);
            var stay = career.Where(l => l.TeamId == old).ToArray();
            if (stay.Length < ReunionGames) return null;
            var left = stay[^1].Date;
            var since = career.Where(l => l.Date > left).Select(l => l.GameId).ToHashSet();
            return facts.PastTeams[old].Concat(facts.Teams[old]).Any(g => since.Contains(g.GameId)) || !facts.Teams[old].Any() ? null : left;
        }

        // Runs are told at set lengths, so the same one does not come back every night.
        private static (int Count, DateOnly From, string Words, decimal Score)? LongRun(PlayerLine[] games)
        {
            int Count(Func<PlayerLine, bool> pass) => games.Reverse().TakeWhile(pass).Count();
            var (thirty, twenty) = (Count(l => l.Points >= 30), Count(l => l.Points >= 20));
            var doubles = Count(l => new[] { l.Points, l.Rebounds ?? 0, l.Assists ?? 0 }.Count(n => n >= 10) >= 2);
            if (thirty >= 5 && thirty % 5 == 0) return (thirty, games[^thirty].Date, "has scored at least 30 in", 62 + (thirty - 5) * 4);
            if (twenty >= 15 && twenty % 5 == 0) return (twenty, games[^twenty].Date, "has scored at least 20 in", 55 + twenty - 15);
            if (doubles >= 10 && doubles % 5 == 0) return (doubles, games[^doubles].Date, "has a double-double in", 54 + (doubles - 10) * 1.5m);
            return null;
        }

        private static readonly string[] Columns = ["Player", "MIN", "PTS", "REB", "AST", "STL", "BLK", "FG", "3PT"];
        private static object[] Cells(PlayerGameStats p) => [StoryArticle.Name(p), (int)p.Minutes, p.Points, p.Rebounds, p.Assists, p.Steals, p.Blocks,
            $"{p.FieldGoalsMade}-{p.FieldGoalsAttempted}", $"{p.ThreePointersMade}-{p.ThreePointersAttempted}"];
        private StoryEvidence BoxLine(PlayerGameStats p) => new($"{StoryArticle.Name(p)}’s line", $"From the {StoryArticle.Day(facts.Day)} box score.", Columns, [Cells(p)], null);

        private StoryEvidence Recent(PlayerGameStats p) => new($"{StoryArticle.Name(p)}’s latest games", $"Latest first, from {facts.Players[p.PlayerId].Count()} regular-season games this season.",
            ["Date", "PTS", "REB", "AST"], facts.Players[p.PlayerId].Reverse().Take(6).Select(l => new object[] { Short(l.Date), l.Points, l.Rebounds ?? (object)"–", l.Assists ?? (object)"–" }).ToArray(), 1);

        private StoryEvidence Results(TeamNight[] games, string title) => new(title, $"Latest first, from {games.Length} regular-season games this season.", ["Date", "Opp.", "Result"],
            games.Reverse().Take(6).Select(g => new object[] { Short(g.Date), facts.Codes.GetValueOrDefault(g.Opponent, "–"), Result(g) }).ToArray(), 2);

        private static StoryEvidence Meetings(TeamNight[] games, string rival) => new($"Games against {rival}", "Latest first. Regular-season games only.", ["Date", "Result"],
            games.Reverse().Select(g => new object[] { g.Date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture), Result(g) }).ToArray(), 1);

        private static string Result(TeamNight g) => $"{(g.Won ? "W" : "L")} {g.Points}–{g.OpponentPoints}";
    }

    private static IEnumerable<string> Tens(params (int Count, string Noun)[] stats) => Some([.. stats.Where(s => s.Count >= 10)]);
    private static IEnumerable<string> Some(params (int Count, string Noun)[] stats) =>
        stats.Where(s => s.Count > 0).Select(s => s.Count == 1 ? $"1 {s.Noun}" : $"{s.Count} {s.Noun}s");
    private static string[] More(int extra, string noun) => extra <= 0 ? [] : [extra == 1 ? $"1 more {noun}" : $"{extra} more {noun}s"];
    private static string List(string[] parts) => parts.Length < 2 ? string.Concat(parts) : $"{string.Join(", ", parts[..^1])} and {parts[^1]}";
    private static string Short(DateOnly day) => day.ToString("MMM d", CultureInfo.InvariantCulture);
    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    private static string Possessive(string name) => name.EndsWith('s') ? $"{name}’" : $"{name}’s";
    private static string Ordinal(int n) => $"{n}{(n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" })}";
}
