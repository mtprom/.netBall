using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Infrastructure.History;
using Xunit;
using Xunit.Abstractions;

namespace NbaDashboard.Api.Tests;

public class ScoringReplayTests(ITestOutputHelper output)
{
    private static readonly DateOnly Start = new(2023, 12, 1);
    private static readonly HistoricalStageScope Season =
        new(HistoricalGameLeague.BaaNba, HistoricalCompetition.RegularSeason, 2023);

    private static readonly GameNames Names = new("0022300015", 1, "Sam Rivers", 1, "Portland", 2, "Boston");

    private static readonly GameNames Volume = new(Names.GameId, 2, "Jo", 2, "Boston", 1, "Portland");
    private static readonly GameNames Run = new("0022300016", 3, "Lee", 3, "Denver", 4, "Miami");
    private static readonly GameNames Drop = new("0022300016", 4, "Ali", 4, "Miami", 3, "Denver");

    [Fact]
    public void CombinedEditionPreservesPlacementsAndWithdrawsSharedProof()
    {
        var cutoff = new DateTimeOffset(2023, 12, 9, 14, 0, 0, TimeSpan.Zero);
        var fixture = new PreviewFixture("0022300017", new(2023, 12, 9), cutoff.AddHours(11),
            new(2, "Boston", 5, 3), new(1, "Portland", 3, 5), "schedule:v1", cutoff, true, true);

        (ScoringCopy[] Stories, FixtureCopy Preview) Edition(bool reverse = false, params string[] withdrawn)
        {
            var replay = Replay(reverse, future: reverse ? 99 : 60,
                second: [50, 50, 4, 5, 7, 9, 5, 50, 40], finish: 41);
            var stories = new List<ScoringCopy>();
            Assert.Equal(new[] { StoryPlacement.Lead, StoryPlacement.Brief, StoryPlacement.Brief },
                replay.Selection.Decisions.Take(3).Select(d => d.Placement));
            foreach (var decision in replay.Selection.Decisions.Where(d =>
                d.Placement is StoryPlacement.Lead or StoryPlacement.Brief))
            {
                var row = decision.Candidate.Evidence.Featured;
                var names = new[] { Names, Volume, Run, Drop }.Single(n => n.PlayerId == row.PlayerId);
                var copy = replay.Write(names, (uint)(decision.Rank - 1), stories.LastOrDefault()?.Template, withdrawn);
                if (copy != null) stories.Add(copy);
            }
            var final = replay.Selection.Library.First(c => c.Evidence.Featured.PlayerId == 1).Evidence.Context.Result;
            var meeting = new PreviewMeeting(final, cutoff, !withdrawn.Contains(final.GameId));
            return (stories.ToArray(), FixtureCopy.Draft(fixture, cutoff, meeting)!);
        }

        var (stories, preview) = Edition();
        foreach (var s in stories)
            output.WriteLine($"{s.Headline}\n{s.Introduction}\n{s.Expanded}\n{s.BriefHeadline}\n{s.Brief}");
        output.WriteLine(preview.Text);
        Assert.Equal(3, stories.Length);
        Assert.Equal(3, stories.Select(s => s.Template).Distinct().Count());
        var lead = stories[0];
        Assert.Equal("Ali scores 0 in Miami’s loss to Denver", lead.Headline);
        Assert.Equal("Against Denver, Ali scored 0 points for Miami. Ali averaged 30 points per game over the previous 7 regular-season appearances. Miami lost to Denver 63–20 in the regular-season game on December 8, 2023.", lead.Introduction);
        Assert.Equal("The median for those 7 appearances was 30 points. The rest of the team combined for 20 points against Denver.", lead.Expanded);
        Assert.Equal("39 points for Sam Rivers", stories[1].BriefHeadline);
        Assert.Equal("In the previous 7 regular-season appearances, Sam Rivers topped out at 17 points. Portland lost to Boston 70–61.", stories[1].Brief);
        Assert.Equal("Denver beats Miami behind 41 from Lee", stories[2].BriefHeadline);
        Assert.Equal("Denver beat Miami 63–20. Lee averaged 40.3 points over the last 3 regular-season appearances, up from 10 points over the preceding 5.", stories[2].Brief);
        Assert.Equal("Boston beat Portland 70–61 on December 8, 2023. They meet again on December 9 at 7:00 PM CT.", preview.Text);

        var rerun = Edition(reverse: true);
        Assert.Equal(JsonSerializer.Serialize(stories), JsonSerializer.Serialize(rerun.Stories));
        Assert.Equal(preview, rerun.Preview);

        var reduced = Edition(false, "0022300002");
        Assert.Equal("result-player", reduced.Stories[0].Template);
        Assert.Equal("result-score", reduced.Stories[2].Template);
        Assert.Null(reduced.Stories[2].Expanded);
        Assert.Equal(stories[1].Brief, reduced.Stories[1].Brief);

        var rematch = Edition(false, Names.GameId);
        Assert.Equal(new[] { Drop.PlayerId, Run.PlayerId }, rematch.Stories.Select(s => s.Featured.PlayerId));
        Assert.Null(rematch.Preview.Meeting);
        Assert.Equal("Boston (5–3) face Portland (3–5). Tipoff is December 9 at 7:00 PM CT.", rematch.Preview.Text);
        Assert.Null(Replay().Write(Names with { Opponent = "PORTLAND" }, 0));
    }

    [Fact]
    public void VolumeKeepsTiedHighAcrossTeamsAndRechecksCorrectedPoints()
    {
        Assert.Null(Replay().Write(Volume, 0));
        ScoringReplay VolumeReplay(int points) =>
            Replay(second: [50, 50, 4, 5, 7, 9, 5, points, 40], transfer: true);
        var copy = VolumeReplay(50).Write(Volume, 1)!;
        Assert.Contains("matches", copy.Headline);
        Assert.Equal(2, copy.Comparison!.PriorLeaders.Count);
        Assert.All(copy.Comparison.Baseline, r => Assert.Equal(5, r.TeamId));
        Assert.Contains("18.6 points", copy.Expanded);
        Assert.Contains("Boston beat Portland 70–61", copy.Brief);
        Assert.Null(VolumeReplay(49).Write(Volume, 1));
        var lower = Replay(second: [55, 0, 0, 0, 0, 0, 0, 50, 40]).Write(Volume, 1)!;
        Assert.DoesNotContain("matches", lower.Headline);
        Assert.Contains("55", lower.Introduction);
    }

    [Fact]
    public void RunsUseSeparateSamplesAndFollowTheWinningClaim()
    {
        var replay = Replay(finish: 41);
        var story = replay.Selection.Library.Single(c => c.Evidence.Featured.PlayerId == 3);
        Assert.IsType<VerifiedScoringRun>(story.Evidence);
        Assert.Single(story.Story.Claims.OfType<VerifiedScoringBreakout>());
        Assert.Null(replay.WriteBreakout(Run, 0));
        var copy = replay.Write(Run, 0)!;
        Assert.Equal(story.Evidence.ClaimKey, copy.ClaimKey);
        Assert.Equal(5, copy.Run!.Earlier.Count);
        Assert.Empty(copy.Run.Earlier.Intersect(copy.Run.Recent));
        Assert.Contains("40.3 points", copy.Introduction);
        Assert.Contains("10 points", copy.Introduction);
        Assert.Contains("40 points", copy.Expanded);
        Assert.Equal(JsonSerializer.Serialize(copy),
            JsonSerializer.Serialize(Replay(reverse: true, finish: 41).Write(Run, 0)));
        foreach (var id in new[] { "0022300002", "0022300014" })
        {
            var simple = replay.Write(Run, 0, withdrawnGames: [id])!;
            Assert.Null(simple.Run);
            Assert.Null(simple.ClaimKey);
            Assert.Null(simple.Comparison);
            Assert.Null(simple.Expanded);
            Assert.DoesNotContain("40", string.Join(" ", simple.Headlines) + simple.Brief + simple.Introduction);
        }
    }

    [Theory]
    [InlineData(0, "0 points")]
    [InlineData(1, "1 point")]
    public void DropsKeepTheResultWithoutAttributingTheOutcome(int points, string label)
    {
        var replay = Replay(drop: points);
        var copy = replay.Write(Drop, 0)!;
        Assert.Contains(label + " for Miami", copy.Introduction);
        Assert.Contains("30 points", copy.Brief);
        Assert.Contains("20 points", copy.Expanded);
        var simple = replay.Write(Drop, 0, withdrawnGames: ["0022300002"])!;
        Assert.Contains(label + " for Miami", simple.Brief);
        Assert.DoesNotContain("despite", string.Join(" ", simple.Headlines));
        Assert.Null(replay.Write(Drop, 0, withdrawnGames: [Drop.GameId]));
    }

    [Fact]
    public void EveryEligibleStoryUsesOneRankedAngleAndThreeLeadChoices()
    {
        var replay = Replay(second: [50, 50, 4, 5, 7, 9, 5, 50, 40], finish: 41);
        var before = replay.Explain();
        foreach (var names in new[] { Names, Volume, Run, Drop })
        {
            var ranked = replay.Selection.Library.Single(c => c.Evidence.Featured.PlayerId == names.PlayerId);
            for (uint seed = 0; seed < 3; seed++)
            {
                var copy = replay.Write(names, seed)!;
                Assert.Equal(ranked.Evidence.ClaimKey, copy.ClaimKey);
                Assert.Equal(3, copy.Headlines.Distinct().Count());
                Assert.InRange(copy.Introduction.Split(' ').Length, 30, 75);
                Assert.NotEqual(copy.Introduction, replay.Write(names, seed, copy.Template)!.Introduction);
            }
        }
        Assert.Equal(before, replay.Explain());
    }

    [Fact]
    public void BreakoutCopyFollowsEligibleReplayAndRotatesWithoutChangingEvidence()
    {
        var copy = Assert.IsType<ScoringCopy>(Replay().WriteBreakout(Names, 0));
        output.WriteLine(JsonSerializer.Serialize(copy));
        Assert.Equal("scoring:0022300015:1", copy.StoryId);
        Assert.Equal(3, copy.Headlines.Distinct().Count());
        Assert.Equal("Sam Rivers scores 39 in Portland’s loss to Boston", copy.Headline);
        Assert.Contains("17 points", copy.Introduction);
        Assert.Contains("7 regular-season appearances", copy.Introduction);
        Assert.Contains("70–61", copy.Introduction);
        for (uint seed = 0; seed < 3; seed++)
        {
            var variant = Replay().WriteBreakout(Names, seed)!;
            Assert.Equal(copy.Headlines[(int)seed], variant.Headline);
            Assert.Contains("December 8, 2023", variant.Introduction);
            Assert.InRange(variant.Introduction.Split(' ').Length, 30, 75);
            var winner = Replay().WriteBreakout(new("0022300016", 3, "Lee", 3, "Denver", 4, "Miami"), seed)!;
            Assert.Contains("Denver beat Miami 73–20", winner.Introduction);
            Assert.InRange(winner.Introduction.Split(' ').Length, 30, 75);
            Assert.Equal(2, winner.Comparison!.PriorLeaders.Count);
        }
        Assert.Contains("lost", copy.Brief);
        Assert.Contains("17", copy.Brief);
        Assert.Contains("6 points per game", copy.Expanded);
        Assert.Contains("22 points", copy.Expanded);
        Assert.Equal(7, copy.Comparison!.Baseline.Count);
        Assert.Equal(JsonSerializer.Serialize(copy),
            JsonSerializer.Serialize(Replay(reverse: true, future: 99).WriteBreakout(Names, 0)));
        var rotated = Replay().WriteBreakout(Names, 0, copy.Template)!;
        Assert.NotEqual(copy.Headline, rotated.Headline);
        Assert.NotEqual(copy.Introduction, rotated.Introduction);
        Assert.Equal(rotated.Headline, Replay().WriteBreakout(Names, 1)!.Headline);
    }

    [Fact]
    public void WithdrawalRemovesDependentCopyWithoutInventingAReplacementHigh()
    {
        var replay = Replay();
        var copy = replay.WriteBreakout(Names, 2, withdrawnGames: ["0022300001"])!;
        Assert.Null(copy.Comparison);
        Assert.Null(copy.Expanded);
        Assert.Null(copy.ClaimKey);
        Assert.Contains("39 points", copy.Introduction);
        Assert.Contains("70–61", copy.Brief);
        Assert.DoesNotContain("17", string.Join(" ", copy.Headlines) + copy.Brief + copy.Introduction);
        Assert.Null(replay.WriteBreakout(Names, 2, withdrawnGames: [Names.GameId]));
        Assert.Null(Replay(omit: 1).WriteBreakout(Names, 0));
        Assert.Null(replay.WriteBreakout(Names with { TeamId = 2 }, 0));
        Assert.Null(replay.WriteBreakout(Names with { Player = " " }, 0));
        Assert.Null(replay.WriteBreakout(new(Names.GameId, 2, "Lee", 2, "Boston", 1, "Portland"), 0));
    }

    [Fact]
    public void ExplainEveryCandidateAcrossTwoGames()
    {
        var replay = Replay();
        Assert.Equal(new[] { "0022300015", "0022300016" }, replay.GameIds);
        Assert.Equal(Start, replay.Coverage.ContinuousVerifiedStart);
        var decisions = replay.Selection.Decisions;
        Assert.Equal(4, decisions.Count);
        var reserve = decisions.Single(d => d.Candidate.Evidence.Featured.PlayerId == 1);
        var routine = decisions.Single(d => d.Candidate.Evidence.Featured.PlayerId == 2);
        Assert.True(reserve.Rank < routine.Rank);
        Assert.Equal(6m, reserve.Candidate.Evidence.Window.PregameAverage);
        Assert.Equal(17, reserve.Candidate.Evidence.Window.PriorHigh);
        Assert.Equal(StoryPlacement.BelowPublicationThreshold, routine.Placement);
        Assert.Equal(LeadDecision.BelowLeadThreshold, routine.LeadReason);
        var winner = decisions[0];
        Assert.Equal(LeadDecision.HighestQualifyingScore, winner.LeadReason);
        Assert.Equal(StoryPlacement.Lead, winner.Placement);
        var run = decisions.Single(d => d.Candidate.Evidence.Featured.PlayerId == 3);
        Assert.Equal(3, run.Candidate.Story.Claims.Count);
        Assert.Contains(run.Candidate.Story.Claims, c => c.Run?.Recent.Count == 3);
        var drop = decisions.Single(d => d.Candidate.Evidence.Featured.PlayerId == 4);
        Assert.IsType<VerifiedScoringDrop>(drop.Candidate.Evidence);
        Assert.Equal(0, drop.Candidate.Evidence.Featured.Points);
        Assert.All(decisions, d =>
        {
            Assert.Equal(7, d.Candidate.Evidence.Window.Baseline.Count);
            Assert.Equal(7, d.Candidate.Evidence.Context.OpponentHistory.Count);
        });

        var report = replay.Explain();
        using var document = JsonDocument.Parse(report);
        var entries = document.RootElement.GetProperty("Decisions");
        Assert.Equal(decisions.Count, entries.GetArrayLength());
        foreach (var decision in decisions)
        {
            var entry = entries[decision.Rank - 1];
            var candidate = decision.Candidate;
            Assert.Equal(candidate.Story.Claims.Count, entry.GetProperty("Claims").GetArrayLength());
            Assert.Equal(candidate.Evidence.ClaimKey, entry.GetProperty("ScoredClaim").GetString());
            Assert.Equal(candidate.Score, entry.GetProperty("Score").Deserialize<ScoringScore>());
            Assert.Equal(decision.LeadReason.ToString(), entry.GetProperty("LeadReason").GetString());
            Assert.Equal(decision.Placement.ToString(), entry.GetProperty("Placement").GetString());
            Assert.Equal(candidate.Evidence.Window.Baseline,
                entry.GetProperty("Window").GetProperty("Baseline").Deserialize<ScoringRow[]>());
        }
        output.WriteLine(report);
        Assert.Equal(report, Replay(reverse: true, future: 99).Explain());
    }

    [Fact]
    public void MissingGameBlocksWholeSlateAndQuietDateRetainsCoverage()
    {
        var incomplete = Replay(omit: 16);
        Assert.Single(incomplete.Coverage.MissingGames);
        Assert.Empty(incomplete.Selection.Decisions);
        var quiet = Replay(day: 10);
        Assert.Equal(Start, quiet.Coverage.ContinuousVerifiedStart);
        Assert.Empty(quiet.GameIds);
        Assert.Empty(quiet.Selection.Decisions);
    }

    private static ScoringReplay Replay(bool reverse = false, int future = 60, int omit = 0, int day = 8,
        int[]? second = null, int finish = 51, int drop = 0, bool transfer = false)
    {
        var games = new List<HistoricalStageGame>();
        var rows = new List<HistoricalStageAppearance>();
        var schedule = new List<HistoricalExpectedGame>();
        var roster = new List<HistoricalAppearanceKey>();
        int[][] points = [
            [17, 0, 4, 5, 4, 6, 6, 39, future],
            second ?? [55, 50, 50, 50, 50, 50, 50, 50, 40],
            [10, 10, 10, 10, 10, 40, 40, finish, 70],
            [30, 30, 30, 30, 30, 30, 30, drop, 10]
        ];
        for (int i = 0; i < 9; i++)
        for (int home = 1; home <= 3; home += 2)
        {
            int number = 2 * i + (home + 1) / 2;
            var id = $"00223{number:D5}";
            var date = Start.AddDays(i);
            if (i < day) schedule.Add(new(id, date));
            var game = new HistoricalStageGame($"game:{id}", id, Season, date, Team(home, 22), Team(home + 1, 20));
            if (number != omit) games.Add(game);

            HistoricalStageTeam Team(int team, int extra)
            {
                int score = points[team - 1][i];
                var scorer = team;
                if (transfer && team == 2 && i < 7) team = 5;
                foreach (var (player, value) in new[] { (scorer, score), (team + 10, extra) })
                {
                    if (i < day) roster.Add(new(id, team, player));
                    if (number != omit)
                        rows.Add(new($"box:{id}:{player}", id, Season.League, team, new(player,
                            new HistoricalAppearance.Played(HistoricalField<int>.Recorded(value), default, default))));
                }
                return new(team, score + extra, [scorer, team + 10]);
            }
        }
        if (reverse)
        {
            games.Reverse();
            rows.Reverse();
            schedule.Reverse();
            roster.Reverse();
        }
        var staged = HistoricalStaging.Stage(games, rows,
            new Dictionary<int, HistoricalStageWindow> { [2023] = new(2023, new(Start, Start.AddDays(30))) });
        Assert.Empty(staged.Rejected);
        return HistoricalBreakouts.Replay(staged, "boxes:v1", new("schedule:v1", schedule, roster),
            Season, Start, Start.AddDays(day - 1));
    }
}
