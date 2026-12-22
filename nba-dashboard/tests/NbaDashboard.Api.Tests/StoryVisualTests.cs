using NbaDashboard.Core.Editorial;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class StoryVisualTests
{
    private static readonly DateTimeOffset Cutoff = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly PhotoSubject Subject = new("game-a", 1, 2, 3, "blue-era");
    private static readonly StoryPhoto Event = new("frame", "v1", Subject, Cutoff.AddDays(-1),
        new PhotoRights("Studio", "Fictional archive", "© Studio", Cutoff.AddDays(-2),
            Cutoff.AddDays(1), DailyUse: true, CommercialUse: true, MarksCleared: true),
        new PhotoCrop("wide", 1200, 800, .4m, .5m, Approved: true),
        "Rivers drives", "Rivers passes a defender", IdentityVerified: true, Available: true);
    private static readonly StoryPhoto File = Event with
    {
        Id = "older", Subject = Subject with { GameId = "game-b" }
    };
    private static readonly VisualBrief Brief = new(Subject, new DateOnly(2026, 2, 1),
        "points-poster", 900, 600, Lead: true, PreferPhoto: true);

    [Fact]
    public void DeliveryRechecksPinnedPhotoWithoutReplacingIssueEvidence()
    {
        var issue = Brief.Select([Event], Cutoff);
        var expiry = Event.Rights.Expires;
        Assert.Equal("Rivers drives", issue.Deliver([Event], expiry.AddTicks(-1)).Photo!.Caption);
        Assert.Equal(new StoryVisual("points-poster", null), issue.Deliver([Event, File], expiry));
        Assert.Null(issue.Deliver([], Cutoff).Photo);
        Assert.Null(issue.Deliver([Event with { Available = false }], Cutoff).Photo);
        Assert.Null(issue.Deliver([Event with { Version = "v2" }], Cutoff).Photo);
        Assert.Equal(Event, issue.Selected);
    }

    [Fact]
    public void ConflictingClearanceBlocksSelectionAndDelivery()
    {
        var revoked = Event with { Rights = Event.Rights with { DailyUse = false } };
        Assert.Equal(File, Brief.Select([Event, revoked, File], Cutoff).Selected);
        var issue = Brief.Select([Event], Cutoff);
        Assert.Null(issue.Deliver([revoked, Event], Cutoff).Photo);
    }

    [Fact]
    public void RelevanceThenStableIdentityAndVisibleFileCredit()
    {
        var other = File with { Id = "a", Subject = File.Subject with { OpponentId = 4 } };
        Assert.Equal(Event, Brief.Select([other, File, Event], Cutoff).Selected);
        var issue = Brief.Select([other, File], Cutoff);
        Assert.Equal(File, issue.Selected);
        Assert.Equal(new PhotoDisplay("older", "v1", File.Crop, "File photo — Rivers drives",
            "© Studio", File.Alt), issue.Deliver([File], Cutoff).Photo);
        var tie = other with { Id = "b" };
        Assert.Equal(other, Brief.Select([tie, other], Cutoff).Selected);
        Assert.Equal(other, Brief.Select([other, tie], Cutoff).Selected);
    }

    [Fact]
    public void UncertainImagesCannotDisplaceArtOrAClearedFile()
    {
        StoryPhoto[] unsafePhotos = [
            Event with { IdentityVerified = false }, Event with { Available = false },
            Event with { Subject = Subject with { PlayerId = 9 } },
            Event with { Subject = Subject with { TeamId = 9 } },
            Event with { Subject = Subject with { OpponentId = 9 } },
            Event with { Subject = Subject with { UniformEra = "red-era" } },
            Event with { Captured = Cutoff.AddTicks(1) },
            Event with { Version = "" }, Event with { Alt = " " },
            Event with { Rights = Event.Rights with { Creator = "" } },
            Event with { Rights = Event.Rights with { Source = "" } },
            Event with { Rights = Event.Rights with { Credit = " " } },
            Event with { Rights = Event.Rights with { DailyUse = false } },
            Event with { Rights = Event.Rights with { CommercialUse = false } },
            Event with { Rights = Event.Rights with { MarksCleared = false } },
            Event with { Rights = Event.Rights with { Starts = Cutoff.AddSeconds(1) } },
            Event with { Rights = Event.Rights with { Expires = Cutoff } },
            Event with { Crop = Event.Crop with { Approved = false } },
            Event with { Crop = Event.Crop with { FocalY = 1.1m } },
            Event with { Crop = Event.Crop with { Width = 600, Height = 400 } },
            Event with { Crop = Event.Crop with { Height = 1800 } }
        ];
        foreach (var photo in unsafePhotos)
        {
            Assert.Null(Brief.Select([photo], Cutoff).Selected);
            Assert.Equal(File, Brief.Select([photo, File], Cutoff).Selected);
        }
        Assert.Null(Brief.Select([], Cutoff).Selected);
        Assert.Null((Brief with { PreferPhoto = false }).Select([Event], Cutoff).Selected);
    }

    [Fact]
    public void LeadCooldownFollowsFrameAcrossVersionsButAllowsSmallerUses()
    {
        var recent = new Dictionary<string, DateOnly> { [Event.Id] = Brief.Edition.AddDays(-29) };
        Assert.Equal(File, Brief.Select([Event, File], Cutoff, recent).Selected);
        Assert.Null(Brief.Select([Event with { Version = "v2" }], Cutoff, recent).Selected);
        Assert.Equal(Event, (Brief with { Lead = false }).Select([Event], Cutoff, recent).Selected);
        recent[Event.Id] = Brief.Edition.AddDays(-30);
        Assert.Equal(Event, Brief.Select([Event], Cutoff, recent).Selected);
    }
}
