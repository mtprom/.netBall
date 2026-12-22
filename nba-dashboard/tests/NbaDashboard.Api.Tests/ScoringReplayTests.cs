using System.Text.Json;
using System.Text.Json.Nodes;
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

    [Fact]
    public void CandidateCanChangeTheLeadWithoutChangingReplayEligibility()
    {
        var replay = Replay();
        var baseline = replay.Selection.Lead!;
        var original = replay.Explain();
        var unchanged = replay.CompareLead(new(25, 25, 15, 15, 10, 10));
        Assert.Same(baseline, unchanged.Baseline);
        Assert.Same(baseline, unchanged.Candidate);
        Assert.False(unchanged.Changed);

        // The routine 50 has lower rarity than any qualifying story.
        // Among eligible stories the reserve has the lowest magnitude.
        var model = new ScoringCandidate(-10, 0, -1, 0, 0, 0);
        var changed = replay.CompareLead(model);
        Assert.Same(baseline, changed.Baseline);
        Assert.Equal(1, changed.Candidate!.Evidence.Featured.PlayerId);
        Assert.True(changed.Changed);
        Assert.Equal(original, replay.Explain());
        output.WriteLine($"Baseline {baseline.Story.StoryId}, candidate {changed.Candidate.Story.StoryId}");
    }

    [Fact]
    public void TiedLeadScoresUseOrdinalStoryIdForEqualHistory()
    {
        var model = new ScoringCandidate(0, 0, 0, 0, 0, 0);
        var tied = Replay().CompareLead(model);
        Assert.Equal(1, tied.Candidate!.Evidence.Featured.PlayerId);
        Assert.Equal(tied.Candidate.Story.StoryId, Replay(reverse: true).CompareLead(model).Candidate!.Story.StoryId);
    }

    [Fact]
    public void EmptySelectionHasNoLeadChange()
    {
        var comparison = Replay(omit: 16).CompareLead(new(1, 0, 0, 0, 0, 0));
        Assert.Null(comparison.Baseline);
        Assert.Null(comparison.Candidate);
        Assert.False(comparison.Changed);
    }

    [Fact]
    public void TrainerRetainsOrderedReplayRevisionsAndExactFeatures()
    {
        var replay = Replay();
        const string reserve = "scoring:0022300015:1";
        const string run = "scoring:0022300016:3";
        var pair = new ScoringComparison(replay.TrainerStory(run), replay.TrainerStory(reserve));
        Assert.Equal(run, pair.Left.Candidate.Story.StoryId);
        Assert.Equal(reserve, pair.Right.Candidate.Story.StoryId);
        var repeated = Replay(reverse: true, future: 99);
        foreach (var side in new[] { pair.Left, pair.Right })
        {
            var id = side.Candidate.Story.StoryId;
            var original = replay.Selection.Decisions.Single(d => d.Candidate.Story.StoryId == id);
            Assert.Same(original.Candidate, side.Candidate);
            Assert.Equal(side.Revision, repeated.TrainerStory(id).Revision);
        }
        Assert.NotEqual(pair.Left.Revision, pair.Right.Revision);
        Assert.Throws<ArgumentException>(() => Replay(omit: 16).TrainerStory(run));
    }

    [Fact]
    public void TrainerStartsEvaluationOnCutoffAndKeepsEarlierRevisionsTogether()
    {
        const string reserve = "scoring:0022300015:1";
        var original = Replay().TrainerStory(reserve);
        var corrected = Replay(reservePoints: 38).TrainerStory(reserve);
        var nextGame = Replay(day: 9).TrainerStory("scoring:0022300017:1");

        var split = TrainerStoryRevision.Split([original, nextGame, corrected], Start.AddDays(8));

        Assert.Equal(new[] { original, corrected }, split.Training);
        Assert.Same(nextGame, Assert.Single(split.Evaluation));
    }

    [Fact]
    public void TrainerRejectsDateCorrectionAcrossCutoffBeforePairing()
    {
        const string reserve = "scoring:0022300015:1";
        var original = Replay().TrainerStory(reserve);
        var moved = Replay(dateOffset: 1).TrainerStory(reserve);
        Assert.NotEqual(original.Revision, moved.Revision);

        Assert.Throws<ArgumentException>(() =>
            TrainerStoryRevision.Split([moved, original], Start.AddDays(8)));
    }

    [Fact]
    public void TrainerRejectsAnotherRevisionOfTheSamePerformanceButAllowsOpponents()
    {
        const string reserve = "scoring:0022300015:1";
        var replay = Replay();
        var original = replay.TrainerStory(reserve);
        var corrected = Replay(reservePoints: 38).TrainerStory(reserve);
        Assert.NotEqual(original.Revision, corrected.Revision);
        Assert.Throws<ArgumentException>(() => new ScoringComparison(original, original));
        Assert.Throws<ArgumentException>(() => new ScoringComparison(original, corrected));
        var opponent = replay.TrainerStory("scoring:0022300015:2");
        Assert.Same(opponent, new ScoringComparison(original, opponent).Right);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TrialsAlternateWithoutExposingPrivateEvidence(int firstDraw)
    {
        var replay = Replay();
        var pair = new ScoringComparison(replay.TrainerStory("scoring:0022300015:1"),
            replay.TrainerStory("scoring:0022300016:4"));
        var names = new Dictionary<int, string> { [1] = "Sam Rivers", [4] = "Jo Lake" };
        var session = new ScoringTrialSession(id => names[id], new Draws(firstDraw, 1 - firstDraw, firstDraw));
        var reserve = new ScoringSummary("Sam Rivers", 39, 6m, 7);
        var drop = new ScoringSummary("Jo Lake", 0, 30m, 7);
        var identified = session.Next(pair);
        Assert.False(identified.Anonymous);
        Assert.Equal(firstDraw == 1, identified.Swapped);
        Assert.Equal(identified.Swapped ? drop : reserve, identified.Left);
        Assert.Equal(identified.Swapped ? reserve : drop, identified.Right);

        names.Clear();
        var blind = session.Next(pair);
        Assert.Same(pair, blind.Pair);
        Assert.NotEqual(identified.Swapped, blind.Swapped);
        var expected = new
        {
            Anonymous = true,
            Left = identified.Right with { PlayerName = null },
            Right = identified.Left with { PlayerName = null }
        };
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(blind));

        names.Add(1, "Sam Rivers");
        names.Add(4, "Jo Lake");
        Assert.Equal(identified.Left, session.Next(pair).Left);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void DecisionsFollowDisplayedSidesAndPreservePrivateContext(int draw)
    {
        var replay = Replay();
        var reserve = replay.TrainerStory("scoring:0022300015:1");
        var run = replay.TrainerStory("scoring:0022300016:3");
        var pair = new ScoringComparison(reserve, run);
        var session = new ScoringTrialSession(id => $"Player {id}", new Draws(draw, draw));
        var left = draw == 0 ? reserve : run;
        var right = draw == 0 ? run : reserve;
        var time = new DateTimeOffset(2026, 12, 21, 8, 15, 0, TimeSpan.FromHours(-5));

        foreach (var trial in new[] { session.Next(pair), session.Next(pair) })
        {
            foreach (var choice in Enum.GetValues<TrialChoice>())
            {
                var decision = trial.Decide(choice, "random control", "baseline-v1", time);
                Assert.Equal(trial.Anonymous, decision.Anonymous);
                Assert.Equal(draw == 1, decision.Swapped);
                Assert.Equal(left.Revision, decision.Left.Revision);
                Assert.Equal(left.Candidate.Score, decision.Left.Features);
                Assert.Equal(right.Revision, decision.Right.Revision);
                Assert.Equal(right.Candidate.Score, decision.Right.Features);
                Assert.Equal("random control", decision.SamplingReason);
                Assert.Equal("baseline-v1", decision.ActiveModelVersion);
                Assert.Equal(time.UtcDateTime, decision.DecidedAtUtc.UtcDateTime);
                Assert.Equal(TimeSpan.Zero, decision.DecidedAtUtc.Offset);
                Assert.Null(decision.Reason);
                Assert.Equal(DiscoveryFlags.None, decision.LeftFlags);
                Assert.Equal(DiscoveryFlags.None, decision.RightFlags);
                Assert.Equal(choice, decision.Choice);
                Assert.Equal(choice == TrialChoice.Left ? left.Revision :
                    choice == TrialChoice.Right ? right.Revision : null, decision.WinningRevision);
            }
        }
    }

    [Fact]
    public void FeedbackCanFlagTheDisplayedWinnerWithoutRejectingTheOtherStory()
    {
        var replay = Replay();
        var pair = new ScoringComparison(replay.TrainerStory("scoring:0022300015:1"),
            replay.TrainerStory("scoring:0022300016:3"));
        var trial = new ScoringTrialSession(id => $"Player {id}", new Draws(1)).Next(pair);
        var decision = trial.Decide(TrialChoice.Left, "control", "v1", DateTimeOffset.UnixEpoch);

        decision.AddFeedback(PreferenceReason.Surprise);
        Assert.Equal(DiscoveryFlags.None, decision.RightFlags);
        Assert.Equal(DiscoveryFlags.None, decision.LeftFlags);

        decision.AddFeedback(left: DiscoveryFlags.InsufficientContext | DiscoveryFlags.ArtificialQualifiers);
        Assert.Equal(PreferenceReason.Surprise, decision.Reason);
        Assert.Equal(TrialChoice.Left, decision.Choice);
        Assert.Equal(pair.Right.Revision, decision.WinningRevision);
        Assert.Equal(DiscoveryFlags.InsufficientContext | DiscoveryFlags.ArtificialQualifiers, decision.LeftFlags);
        Assert.Equal(DiscoveryFlags.None, decision.RightFlags);

        var neither = trial.Decide(TrialChoice.Neither, "control", "v1", DateTimeOffset.UnixEpoch);
        neither.AddFeedback(right: DiscoveryFlags.MisleadingComparison);
        Assert.Null(neither.Reason);
        Assert.Null(neither.WinningRevision);
        Assert.Equal(TrialChoice.Neither, neither.Choice);
        Assert.Equal(DiscoveryFlags.None, neither.LeftFlags);
        Assert.Equal(DiscoveryFlags.MisleadingComparison, neither.RightFlags);
    }

    [Fact]
    public void CandidateChangesClosestPairWithoutChangingBaselineSampling()
    {
        var replay = Replay();
        var reserve = replay.TrainerStory("scoring:0022300015:1");
        var opponent = replay.TrainerStory("scoring:0022300015:2");
        var run = replay.TrainerStory("scoring:0022300016:3");
        TrainerStoryRevision[] stories = [reserve, opponent, run];

        var baseline = new ScoringSampler(stories, new SamplingDraws(1));
        var original = baseline.Next()!.Value.Pair;
        Assert.Equal((reserve, run), (original.Left, original.Right));

        // Negative magnitude puts 85 and 83.33 together, ahead of 65.
        var model = new ScoringCandidate(0, 0, -1, 0, 0, 0);
        var sampler = new ScoringSampler(stories, new SamplingDraws(1, 0, 1), model);
        var first = sampler.Next()!.Value;
        Assert.Equal((run, opponent), (first.Pair.Left, first.Pair.Right));
        Assert.Equal("random control", sampler.Next()!.Value.SamplingReason);
        var last = sampler.Next()!.Value.Pair;
        Assert.Equal((run, reserve), (last.Left, last.Right));
        Assert.Null(sampler.Next());
    }

    [Fact]
    public void SamplerMixesClosestScoresAndRandomControlsWithoutRepeatingRevisions()
    {
        var replay = Replay();
        var reserve = replay.TrainerStory("scoring:0022300015:1");
        var opponent = replay.TrainerStory("scoring:0022300015:2");
        var run = replay.TrainerStory("scoring:0022300016:3");
        var corrected = Replay(reservePoints: 38).TrainerStory("scoring:0022300015:1");
        var later = Replay(day: 9).TrainerStory("scoring:0022300017:1");
        var split = TrainerStoryRevision.Split([reserve, opponent, run, corrected, later], Start.AddDays(8));
        var ranked = new[] { reserve, opponent, run }.OrderBy(s => s.Candidate.Score.Total).ToArray();

        var sampler = new ScoringSampler(split.Training, new SamplingDraws(1, 0, 1));
        var close = sampler.Next()!.Value;
        Assert.Equal("close scores", close.SamplingReason);
        decimal Gap(TrainerStoryRevision a, TrainerStoryRevision b) =>
            Math.Abs(a.Candidate.Score.Total - b.Candidate.Score.Total);
        Assert.Equal(Math.Min(Gap(ranked[0], ranked[1]), Gap(ranked[1], ranked[2])),
            Gap(close.Pair.Left, close.Pair.Right));

        var control = sampler.Next()!.Value;
        Assert.Equal("random control", control.SamplingReason);
        // Index one selects the second remaining pair in ascending score order.
        Assert.Same(close.Pair.Left == ranked[0] ? ranked[1] : ranked[0], control.Pair.Left);
        Assert.Same(ranked[2], control.Pair.Right);
        var last = sampler.Next()!.Value;
        var pairs = new[] { close.Pair, control.Pair, last.Pair };
        Assert.Equal(3, pairs.Select(p => (p.Left, p.Right)).Distinct().Count());
        Assert.All(pairs, p =>
        {
            Assert.Contains(p.Left, ranked);
            Assert.Contains(p.Right, ranked);
            Assert.True(p.Left.Candidate.Score.Total < p.Right.Candidate.Score.Total);
        });
        Assert.Null(sampler.Next());
        Assert.Null(new ScoringSampler(split.Evaluation).Next());
        Assert.Null(new ScoringSampler([]).Next());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ExamplesSubtractDisplayedLoserAndSeparateHeldOutChoices(int draw)
    {
        var replay = Replay();
        var reserve = replay.TrainerStory("scoring:0022300015:1");
        var opponent = replay.TrainerStory("scoring:0022300015:2");
        var later = Replay(day: 9);
        var star = later.TrainerStory("scoring:0022300017:1");
        var run = later.TrainerStory("scoring:0022300018:3");
        TrainerStoryRevision[] stories = [reserve, opponent, star, run];
        var cutoff = Start.AddDays(8);
        var session = new ScoringTrialSession(id => $"Player {id}", new Draws(draw, draw, draw));
        var first = session.Next(new(reserve, opponent));
        var second = session.Next(new(star, run));
        var decisions = Enum.GetValues<TrialChoice>().Select(choice =>
            first.Decide(choice, "control", "v1", DateTimeOffset.UnixEpoch)).ToList();
        var heldOut = second.Decide(TrialChoice.Right, "control", "v1", DateTimeOffset.UnixEpoch);
        decisions.Add(heldOut);

        var examples = ScoringExample.Prepare(decisions, stories, cutoff);

        Assert.Collection(examples.Training,
            e => Check(e, decisions[0], reserve, opponent),
            e => Check(e, decisions[1], opponent, reserve));
        Check(Assert.Single(examples.Evaluation), heldOut, run, star);

        var mixed = session.Next(new(reserve, star)).Decide(TrialChoice.Left, "control", "v1", DateTimeOffset.UnixEpoch);
        Assert.Throws<ArgumentException>(() => ScoringExample.Prepare([mixed], stories, cutoff));
        Assert.Throws<ArgumentException>(() => ScoringExample.Prepare([heldOut], [reserve, opponent], cutoff));

        void Check(ScoringExample example, Infrastructure.History.ScoringDecision decision, TrainerStoryRevision winner, TrainerStoryRevision loser)
        {
            Assert.Same(decision, example.Decision);
            if (draw == 1) (winner, loser) = (loser, winner);
            var a = winner.Candidate.Score;
            var b = loser.Candidate.Score;
            var delta = example.Difference;
            Assert.Equal(a.Rarity - b.Rarity, delta.Rarity);
            Assert.Equal(a.Departure - b.Departure, delta.Departure);
            Assert.Equal(a.Magnitude - b.Magnitude, delta.Magnitude);
            Assert.Equal(a.Significance - b.Significance, delta.Significance);
            Assert.Equal(a.HistoricalContext - b.HistoricalContext, delta.HistoricalContext);
            Assert.Equal(a.Narrative - b.Narrative, delta.Narrative);
        }
    }

    [Fact]
    public void AgreementCountsOnlyHeldOutWinsAndReportsTiesByMode()
    {
        var replay = Replay();
        var pair = new ScoringComparison(replay.TrainerStory("scoring:0022300015:1"),
            replay.TrainerStory("scoring:0022300015:2"));
        var session = new ScoringTrialSession(id => $"Player {id}", new Draws(0, 1));
        var named = session.Next(pair).Decide(TrialChoice.Left, "control", "v1", DateTimeOffset.UnixEpoch);
        var hidden = session.Next(pair).Decide(TrialChoice.Right, "control", "v1", DateTimeOffset.UnixEpoch);
        var candidate = new ScoringCandidate(1, 0, 0, 0, 0, 0);
        ScoringExample training = new(named, new(1, 0, 0, 0, 0, 0));
        var report = ScoringAgreement.Measure(candidate, ([training], [
            new(named, new(10, -10, 0, 0, 0, 0)),
            new(hidden, new(-1, 10, 0, 0, 0, 0)),
            new(hidden, new(0, -5, 0, 0, 0, 0))
        ]));

        Assert.Equal(new ScoringAgreement(3, 1, 1, 1, 1), report.Overall);
        Assert.Equal(new ScoringAgreement(1, 1, 0, 0, 1), report.Identified);
        Assert.Equal(new ScoringAgreement(2, 0, 1, 1, 0), report.Anonymous);
        Assert.Equal(0d, report.Anonymous.CandidateRate);
        Assert.Equal(.5, report.Anonymous.BaselineRate);
        Assert.Equal(1d / 3, report.Overall.CandidateRate);

        var empty = ScoringAgreement.Measure(candidate, ([training], []));
        Assert.Equal(0, empty.Overall.Total);
        Assert.Null(empty.Overall.CandidateRate);
        Assert.Null(empty.Identified.BaselineRate);
        Assert.Null(empty.Anonymous.CandidateRate);
    }

    [Fact]
    public void CandidateLearnsOnlyFromTrainingWins()
    {
        var replay = Replay();
        var reserve = replay.TrainerStory("scoring:0022300015:1");
        var opponent = replay.TrainerStory("scoring:0022300015:2");
        var later = Replay(day: 9);
        var star = later.TrainerStory("scoring:0022300017:1");
        var run = later.TrainerStory("scoring:0022300018:3");
        var session = new ScoringTrialSession(id => $"Player {id}", new Draws(0, 0));
        var early = session.Next(new(reserve, opponent));
        var late = session.Next(new(star, run));

        ScoringCandidate? Fit(TrialChoice training, TrialChoice evaluation) =>
            ScoringCandidate.Fit(ScoringExample.Prepare([
                early.Decide(training, "control", "v1", DateTimeOffset.UnixEpoch),
                late.Decide(evaluation, "control", "v1", DateTimeOffset.UnixEpoch)
            ], [reserve, opponent, star, run], Start.AddDays(8)));

        Assert.Null(Fit(TrialChoice.Skip, TrialChoice.Left));
        var model = Assert.IsType<ScoringCandidate>(Fit(TrialChoice.Right, TrialChoice.Left));
        Assert.Equal(model, Fit(TrialChoice.Right, TrialChoice.Left));
        Assert.Equal(model, Fit(TrialChoice.Right, TrialChoice.Right));
        var a = reserve.Candidate.Score;
        var b = opponent.Candidate.Score;
        Assert.True(model.Score(b) > model.Score(a));
        var reversed = Assert.IsType<ScoringCandidate>(Fit(TrialChoice.Left, TrialChoice.Left));
        Assert.True(reversed.Score(a) > reversed.Score(b));

        // At the L2-regularized optimum for one win, lambda * w = x / (1 + exp(w.x)).
        var margin = model.Score(b) - model.Score(a);
        var normSquared = new[] { b.Rarity - a.Rarity, b.Departure - a.Departure,
            b.Magnitude - a.Magnitude, b.Significance - a.Significance,
            b.HistoricalContext - a.HistoricalContext, b.Narrative - a.Narrative }
            .Sum(x => Math.Pow((double)x / 100, 2));
        Assert.Equal(normSquared / (1 + Math.Exp(margin)), 0.1 * margin, 9);
    }

    [Fact]
    public void StabilityOmitsOneTrainingWinAtATimeOnEligibleEditionsOnly()
    {
        var replay = Replay();
        var original = replay.Explain();
        const string reserve = "scoring:0022300015:1";
        const string drop = "scoring:0022300016:4";
        var pair = new ScoringComparison(replay.TrainerStory(reserve), replay.TrainerStory(drop));
        var trial = new ScoringTrialSession(id => $"Player {id}", new Draws(0)).Next(pair);
        ScoringExample Win(TrialChoice choice) => ScoringExample.Prepare(
            [trial.Decide(choice, "control", "v1", DateTimeOffset.UnixEpoch)],
            [pair.Left, pair.Right], Start.AddDays(8)).Training.Single();
        var left = Win(TrialChoice.Left);
        var right = Win(TrialChoice.Right);
        var quiet = Replay(day: 10);

        var stable = ScoringReview.Prepare(([left, left], []), [replay, quiet]);
        Assert.Single(stable.ChangedLeads);
        Assert.Equal(2, stable.Stability!.Refits);
        Assert.Equal(1, stable.Stability.EligibleEditions);
        Assert.Empty(stable.Stability.Changes);

        // Opposing votes cancel. The full fit breaks the tie by story ID.
        var sensitive = ScoringReview.Prepare(([left, right], []), [replay, quiet]);
        var change = Assert.Single(sensitive.Stability!.Changes);
        Assert.Equal(new LeadShift(0, Start.AddDays(7), reserve, drop), change);
        output.WriteLine(JsonSerializer.Serialize(sensitive.Stability));
        Assert.Null(ScoringReview.Prepare(([left, right], []), [quiet]).Stability);
        Assert.Null(ScoringReview.Prepare(([left], []), [replay]).Stability);
        Assert.Null(ScoringReview.Prepare(([], []), [replay]).Stability);
        Assert.Equal(original, replay.Explain());
    }

    [Fact]
    public void ReviewShowsFittedWeightsHeldOutAgreementAndOnlyChangedLeads()
    {
        var replay = Replay();
        var original = replay.Explain();
        var later = Replay(day: 9);
        var reserve = replay.TrainerStory("scoring:0022300015:1");
        var drop = replay.TrainerStory("scoring:0022300016:4");
        var star = later.TrainerStory("scoring:0022300017:1");
        var run = later.TrainerStory("scoring:0022300018:3");
        var session = new ScoringTrialSession(id => $"Player {id}", new Draws(0, 0));
        var examples = ScoringExample.Prepare([
            session.Next(new(reserve, drop)).Decide(TrialChoice.Left, "control", "v1", DateTimeOffset.UnixEpoch),
            session.Next(new(star, run)).Decide(TrialChoice.Right, "control", "v1", DateTimeOffset.UnixEpoch)
        ], [reserve, drop, star, run], Start.AddDays(8));

        var review = ScoringReview.Prepare(examples, [replay, Replay(day: 10)]);
        output.WriteLine(JsonSerializer.Serialize(review, new JsonSerializerOptions { WriteIndented = true }));
        Assert.Null(review.Stability);
        var win = examples.Training.Single();
        var stable = ScoringReview.Prepare(([win, win], examples.Evaluation), [replay]);
        Assert.Equal(2, stable.Stability!.Refits);
        Assert.Empty(stable.Stability.Changes);
        Assert.Equal(1, review.TrainingCount);
        Assert.Equal(1, review.EvaluationCount);
        Assert.Equal(ScoringCandidate.Fit(examples), review.ProposedWeights);
        Assert.Contains("log odds per 100 feature points", review.Units);
        Assert.Equal(ScoringAgreement.Measure(review.ProposedWeights!, examples).Overall, review.Overall);
        Assert.Equal(review.Overall, review.Anonymous);
        Assert.Null(review.Identified!.CandidateRate);
        Assert.Equal(2, review.EditionsCompared);
        var change = Assert.Single(review.ChangedLeads);
        Assert.Equal(Start.AddDays(7), change.Date);
        Assert.Equal(drop.Candidate.Story.StoryId, change.Baseline);
        Assert.NotEqual(change.Baseline, change.Candidate);
        Assert.Equal(original, replay.Explain());

        var heldOutOnly = ScoringReview.Prepare(([], examples.Evaluation), [replay]);
        Assert.Equal(1, heldOutOnly.EvaluationCount);
        Assert.Null(heldOutOnly.ProposedWeights);
        Assert.Null(heldOutOnly.Overall);
        Assert.Equal(0, heldOutOnly.EditionsCompared);
        var trainingOnly = ScoringReview.Prepare((examples.Training, []), []);
        Assert.NotNull(trainingOnly.ProposedWeights);
        Assert.Null(trainingOnly.Overall!.CandidateRate);
        Assert.Contains("No held-out", trainingOnly.Limitations);
    }

    [Fact]
    public void EmptyReviewDoesNotImplyZeroAgreementOrAnUnchangedEdition()
    {
        var review = ScoringReview.Prepare(([], []), []);
        Assert.Equal(0, review.TrainingCount);
        Assert.Equal(0, review.EvaluationCount);
        Assert.Null(review.ProposedWeights);
        Assert.Null(review.Overall);
        Assert.Null(review.Identified);
        Assert.Null(review.Anonymous);
        Assert.Empty(review.ChangedLeads);
        Assert.Contains("No training", review.Limitations);
    }

    [Fact]
    public void OnlyThePendingReviewCanBeApprovedAndRollbackRestoresExactVersions()
    {
        var replay = Replay();
        var original = replay.Explain();
        var reserve = replay.TrainerStory("scoring:0022300015:1");
        var drop = replay.TrainerStory("scoring:0022300016:4");
        var trials = new ScoringTrialSession(id => $"Player {id}", new Draws(0, 0));
        var versions = new OfflineScoringVersions();
        var baseline = versions.Active;

        ScoringReview Review(TrialChoice choice)
        {
            var decision = trials.Next(new(reserve, drop)).Decide(choice, "control",
                versions.Active.Id, DateTimeOffset.UnixEpoch);
            return ScoringReview.Prepare(ScoringExample.Prepare([decision], [reserve, drop],
                Start.AddDays(8)), [replay]);
        }

        var first = versions.Review(Review(TrialChoice.Left));
        var second = versions.Review(Review(TrialChoice.Right));
        Assert.NotEqual(first.Report!.ProposedWeights, second.Report!.ProposedWeights);
        Assert.False(versions.Approve(first));
        Assert.False(versions.Approve(second with { Report = first.Report }));
        Assert.Same(baseline, versions.Active);

        Assert.True(versions.Approve(second));
        Assert.Same(second, versions.Active);
        Assert.False(versions.Approve(second));
        var third = versions.Review(first.Report);
        Assert.NotEqual(first.Id, third.Id);
        Assert.Same(second, versions.Active);
        Assert.True(versions.Approve(third));
        Assert.Same(third, versions.Active);

        var pending = versions.Review(second.Report);
        Assert.True(versions.Rollback());
        Assert.Same(second, versions.Active);
        Assert.False(versions.Approve(pending));
        Assert.True(versions.Rollback());
        Assert.Same(baseline, versions.Active);
        Assert.False(versions.Rollback());
        Assert.Equal(original, replay.Explain());
    }

    [Fact]
    public void ReviewWithoutWeightsCannotBeApproved()
    {
        var versions = new OfflineScoringVersions();
        var baseline = versions.Active;
        var empty = versions.Review(ScoringReview.Prepare(([], []), []));
        Assert.False(versions.Approve(empty));
        Assert.Same(baseline, versions.Active);
        Assert.False(versions.Rollback());
    }

    private sealed class SamplingDraws(params int[] modes) : Random
    {
        private int index;
        public override int Next(int maxValue)
        {
            Assert.Equal(5, maxValue);
            return modes[index++];
        }

        public override long NextInt64(long maxValue)
        {
            Assert.Equal(2L, maxValue);
            return 1;
        }
    }

    [Fact]
    public void BrowserFixtureMatchesOnlyPublicTrialSummaries()
    {
        var trials = PracticeTrials();
        var expected = JsonSerializer.SerializeToNode(trials, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "trainer-trials.json"));
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(fixture)), $"Expected {expected}");
    }

    [Fact]
    public void BrowserChoicesRetainDisplayedRevisionsAndFeedback()
    {
        var trials = PracticeTrials();
        var fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "trainer-choices.json"));
        var inputs = JsonNode.Parse(fixture)!.AsArray();
        TrialChoice[] choices = [TrialChoice.Right, TrialChoice.Left, TrialChoice.Both, TrialChoice.Neither, TrialChoice.Skip];
        Assert.Equal(2 * trials.Length, inputs.Count);
        for (int i = 0; i < inputs.Count; i++)
        {
            int index = i % trials.Length;
            var trial = trials[index];
            bool swapped = i >= trials.Length;
            var left = swapped ? trial.Pair.Right : trial.Pair.Left;
            var right = swapped ? trial.Pair.Left : trial.Pair.Right;
            var decision = PracticeChoice.Read(inputs[i]!.ToJsonString(), trials, "practice", "baseline", DateTimeOffset.UnixEpoch);
            Assert.Equal(swapped, decision.Swapped);
            Assert.Equal(trial.Anonymous, decision.Anonymous);
            Assert.Equal(left.Revision, decision.Left.Revision);
            Assert.Equal(right.Revision, decision.Right.Revision);
            Assert.Equal(left.Candidate.Score, decision.Left.Features);
            Assert.Equal(right.Candidate.Score, decision.Right.Features);
            Assert.Equal(choices[index], decision.Choice);
            Assert.Equal(index switch { 0 => right.Revision, 1 => left.Revision, _ => null }, decision.WinningRevision);
            Assert.Equal(index == 1 ? PreferenceReason.RepresentationOfTheNight : (PreferenceReason?)null, decision.Reason);
            Assert.Equal(index == 1 ? DiscoveryFlags.ArtificialQualifiers | DiscoveryFlags.Other : DiscoveryFlags.None, decision.LeftFlags);
            Assert.Equal(index == 1 ? DiscoveryFlags.MisleadingComparison : DiscoveryFlags.None, decision.RightFlags);
        }
    }

    [Fact]
    public void BrowserChoicesRejectInvalidInputs()
    {
        var trials = PracticeTrials();
        var input = JsonNode.Parse("""{"trialIndex":0,"swapped":false,"choice":"Both","leftFlags":0,"rightFlags":0}""")!.AsObject();
        void Read() => PracticeChoice.Read(input.ToJsonString(), trials, "practice", "baseline", DateTimeOffset.UnixEpoch);
        Read(); // Reason may be omitted.
        foreach (var key in input.Select(p => p.Key).ToArray())
        {
            var original = input[key];
            input.Remove(key);
            Assert.Throws<JsonException>(Read);
            input[key] = original;
        }
        foreach (var (key, value) in new (string, JsonNode?)[]
        {
            ("trialIndex", -1), ("trialIndex", trials.Length), ("choice", "1"), ("choice", "Left, Right"),
            ("choice", "left"), ("choice", null), ("reason", 0), ("reason", 7), ("leftFlags", -1), ("rightFlags", 16)
        })
        {
            var original = input[key];
            input[key] = value;
            Assert.ThrowsAny<ArgumentException>(Read);
            input[key] = original;
        }
        input["swapped"] = 1;
        Assert.Throws<JsonException>(Read);
    }

    [Fact]
    public void TrainerBatchRequiresBothPartitionsAndReviewsOnlyMatchingSavedDecisions()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var store = new TrainerStore(path);
            var cutoff = Start.AddDays(8);
            var training = Replay();
            var evaluation = Replay(day: 9, scores: Enumerable.Range(1, 4)
                .Select(id => new[] { 8, 8, 8, 8, 8, 8, 8, 8, 40 + id }).ToArray());
            var incomplete = new TrainerBatch([training], cutoff);
            Assert.Throws<InvalidDataException>(() => incomplete.Prepare(store, id => $"Test {id}"));
            Assert.False(File.Exists(path));

            ScoringReplay[] editions = [training, evaluation];
            var batch = new TrainerBatch(editions, cutoff);
            batch.Prepare(store, id => $"Test {id}");
            var state = store.Execute()!;
            for (var index = 0; index < state.Pairs.Length; index++)
            {
                var pair = state.Pairs[index];
                Assert.Equal(index % 2 == 1, pair.Anonymous);
                state = store.Execute(new(Guid.NewGuid(), state.Revision, index,
                    pair.Left.Points > pair.Right.Points ? "Left" : "Right", null, 0, 0))!;
            }
            var review = batch.Review(new TrainerStore(path));
            Assert.True(review.TrainingCount > 0);
            Assert.Equal(6, review.EvaluationCount);
            Assert.Equal(6, review.Overall!.Total);
            Assert.NotNull(review.ProposedWeights);
            Assert.Throws<InvalidDataException>(() => new TrainerBatch(editions, cutoff.AddDays(1)).Review(store));
            Assert.Throws<InvalidDataException>(() => incomplete.Review(store));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OfflineApprovalBindsLatestEvidenceAndRestoresPriorReportAcrossReopens()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var cutoff = Start.AddDays(8);
            var training = Replay();
            var original = training.Explain();
            var evaluation = Replay(day: 9, scores: Enumerable.Range(1, 4)
                .Select(id => new[] { 8, 8, 8, 8, 8, 8, 8, 8, 40 + id }).ToArray());
            var batch = new TrainerBatch([training, evaluation], cutoff);
            TrainerStore Open() => new(path);
            batch.Prepare(Open(), id => $"Test {id}");
            string? Review(string? id = null, string hash = "fixture") =>
                Open().Review(batch, "synthetic", hash, cutoff, id).ApprovalId;

            Assert.Null(Review());
            Assert.Throws<InvalidDataException>(() => Review("missing"));
            var state = Open().Execute()!;
            for (int i = 0; i < state.Pairs.Length; i++)
            {
                var pair = state.Pairs[i];
                state = Open().Execute(new(Guid.NewGuid(), state.Revision, i,
                    pair.Left.Points < pair.Right.Points ? "Left" : "Right", null, 0, 0))!;
                if (i == 0) Assert.Null(Review());
            }

            var stale = Assert.IsType<string>(Review());
            var first = Assert.IsType<string>(Review());
            Assert.Null(Open().Active());
            Assert.Throws<InvalidDataException>(() => Review(stale));
            Assert.Throws<InvalidDataException>(() => Review(first, "different"));
            Assert.Equal(first, Review(first));
            Assert.Throws<InvalidDataException>(() => Review(first));
            var saved = JsonSerializer.Serialize(Open().Active());
            Assert.Equal(first, Open().Active()!.Id);

            var outdated = Assert.IsType<string>(Review());
            Open().Execute(new(Guid.NewGuid(), state.Revision, state.Decisions.Length - 1,
                null, PreferenceReason.RepresentationOfTheNight, 0, 0));
            Assert.Throws<InvalidDataException>(() => Review(outdated));
            var second = Assert.IsType<string>(Review());
            Assert.Equal(second, Review(second));
            Assert.Throws<InvalidDataException>(() => Open().Rollback(first));
            var pending = Assert.IsType<string>(Review());
            Assert.Equal(first, Open().Rollback(second)!.Id);
            Assert.Throws<InvalidDataException>(() => Review(pending));
            Assert.Equal(saved, JsonSerializer.Serialize(Open().Active()));
            Assert.Null(Open().Rollback(first));
            Assert.Null(Open().Active());
            Assert.Throws<InvalidDataException>(() => Open().Rollback(first));
            Assert.Equal(original, training.Explain());
        }
        finally { File.Delete(path); }
    }

    internal static ScoringTrial[] PracticeTrials(int draw = 0)
    {
        var names = new Dictionary<int, string>();
        var session = new ScoringTrialSession(id => names[id], new Draws(draw, draw, draw, draw, draw));
        return [
            Trial("Sam Rivers", 39, 6, "Alex Lake", 50, 28),
            Trial("Hidden A", 0, 24, "Hidden B", 45, 19),
            Trial("Kai West", 32, 8, "Eli North", 55, 31),
            Trial("Hidden C", 41, 17, "Hidden D", 12, 33),
            Trial("Lee Hill", 48, 25, "Jay Reed", 28, 5)
        ];

        // Each practice pair uses an independent fictional slate with seven prior games.
        ScoringTrial Trial(string left, int points, int average, string right, int otherPoints, int otherAverage)
        {
            names[1] = left;
            names[4] = right;
            var replay = Replay(scores: [Line(average, points), Line(15, 15),
                Line(15, 15), Line(otherAverage, otherPoints)]);
            return session.Next(new(replay.TrainerStory("scoring:0022300015:1"),
                replay.TrainerStory("scoring:0022300016:4")));
        }

        static int[] Line(int average, int points) => [.. Enumerable.Repeat(average, 7), points, 10];
    }

    private sealed class Draws(params int[] values) : Random
    {
        private int index;
        public override int Next(int maxValue)
        {
            Assert.Equal(2, maxValue);
            return values[index++];
        }
    }

    private static ScoringReplay Replay(bool reverse = false, int future = 60, int omit = 0, int day = 8,
        int reservePoints = 39, int dateOffset = 0, int[][]? scores = null,
        int[]? second = null, int finish = 51, int drop = 0, bool transfer = false)
    {
        var games = new List<HistoricalStageGame>();
        var rows = new List<HistoricalStageAppearance>();
        var schedule = new List<HistoricalExpectedGame>();
        var roster = new List<HistoricalAppearanceKey>();
        int[][] points = scores ?? [
            [17, 0, 4, 5, 4, 6, 6, reservePoints, future],
            second ?? [55, 50, 50, 50, 50, 50, 50, 50, 40],
            [10, 10, 10, 10, 10, 40, 40, finish, 70],
            [30, 30, 30, 30, 30, 30, 30, drop, 10]
        ];
        for (int i = 0; i < 9; i++)
        for (int home = 1; home <= 3; home += 2)
        {
            int number = 2 * i + (home + 1) / 2;
            var id = $"00223{number:D5}";
            var date = Start.AddDays(i + dateOffset);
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
            Season, Start, Start.AddDays(day - 1 + dateOffset));
    }
}
