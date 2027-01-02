using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

public partial class TelegramDeskTests
{
    [Fact]
    public async Task TenStoriesKeepTheirCopyAcrossMovesAndCorrectionWithoutApproval()
    {
        var sample = list.Stories[1];
        var ten = list with { Stories = Enumerable.Range(0, 10)
            .Select(i => sample with { GameId = $"demo{i}", Points = 50, Result = "Won 101–51", Article = null, Headline = "Alex Lake scored 50" }).ToArray() };
        store.Tick(now, ten);
        await bot.Poll();
        var expired = Button("Hold");
        await Tap(Button("‹ Previous"));
        Assert.Contains("10 of 10", card.GetProperty("text").GetString());
        Assert.Equal("auto", Current.Decision);
        await Tap(Button("Next ›"));
        await Tap(expired);
        Assert.Equal("auto", Current.Decision);
        await Tap(Button("‹ Previous"));
        await Tap(Button("Brief 1"));
        await Tap(Button("Next headline"));
        await Tap(Button("Edit headline"));
        bot = NewBot();
        var prompt = sent;
        await Reply(prompt, "Alex Lake scored 51");
        await Reply(prompt, "Lake had 51 points");
        await Reply(prompt, "Lake had 50 assists");
        await Reply(prompt, "Teammates scored 50");
        Assert.DoesNotContain("51", Current.Copy!.Values.Single().Headline);
        await Reply(prompt, "Lake · 50");
        await Tap(Button("Edit intro"));
        await Reply(sent, "  Lake <&> the crowd  ");
        await Tap(Button("Choose J"));
        await Tap(Button("Add tagline"));
        await Reply(sent, "Lake at the buzzer");
        await Tap(Button("Brief 2"));
        await Tap(Button("Choose J"));
        var issue = EditionStore.Public(Current, "fictional");
        Assert.Equal(7, issue.ReadingRoom.Length);
        Assert.Equal(10, issue.Stories.Concat(issue.ReadingRoom).Select(s => s.Id).Distinct().Count());
        var print = issue.Stories[0];
        Assert.Equal(("Lake · 50", "Lake at the buzzer", "  Lake <&> the crowd  "), (print.Headline, print.Deck, print.Body[0]));
        await Tap(Button("Demote"));
        var room = EditionStore.Public(Current, "fictional").ReadingRoom;
        var moved = Assert.Single(room, story => story.Id == print.Id);
        Assert.Equal(("Lake · 50", "  Lake <&> the crowd  "), (moved.Headline, moved.Deck));
        await Tap(Button("Choose J"));
        await Tap(Button("Edit headline"));
        var pending = sent;
        var corrected = ten with { Stories = [.. ten.Stories[..9], sample with
            { GameId = "demo9", Points = 49, Headline = "Alex Lake scored 49" }] };
        store.Tick(now, corrected);
        await Reply(pending, "Lake · 50");
        Assert.Empty(Current.Copy!);
        Assert.Null(Current.Tagline);
        Assert.NotEmpty(Current.History!);
        Assert.Contains("Evidence changed", card.GetProperty("text").GetString());
        var published = store.Tick(now.AddMinutes(30), corrected);
        Assert.Equal("published", published.Status);
        Assert.Equal("Alex Lake scored 49", EditionStore.Public(published, "fictional").Stories[0].Headline);
    }

    [Fact]
    public async Task APointsTotalCannotSubstantiateAssists()
    {
        await bot.Poll();
        await Tap(Button("Next ›"));
        await Tap(Button("Edit intro"));
        var prompt = sent;
        await Reply(prompt, "Lake had 51 assists");
        await Reply(prompt, "Lake had fifty assists");
        await Reply(prompt, "Lake had a triple-double");
        Assert.Empty(Current.Copy ?? []);
        await Reply(prompt, "Lake had 51 points");
        Assert.Equal("Lake had 51 points", Current.Copy!.Values.Single().Intro);
    }

    [Fact]
    public async Task ADamagedChatFileStartsOverAndCountsInWordsAreRefused()
    {
        await bot.Poll();
        File.WriteAllText(Path.Combine(dir.FullName, "telegram.json"), "");
        bot = NewBot();
        await bot.Poll();
        await Tap(Button("Next ›"));
        await Tap(Button("Edit intro"));
        var prompt = sent;
        foreach (var claim in new[] { "Lake won by two", "Lake made it a tenth straight", "Lake had his greatest night", "Lake led the league" })
            await Reply(prompt, claim);
        Assert.Empty(Current.Copy ?? []);
        await Reply(prompt, "Lake made one quiet night loud");
        Assert.Single(Current.Copy!);
    }

    [Fact]
    public async Task PendingIntroCannotFollowNavigationOrReleaseAHold()
    {
        await bot.Poll();
        await Tap(Button("Edit intro"));
        var prompt = sent;
        await Tap(Button("Next ›"));
        await Reply(prompt, "A late reply");
        Assert.Empty(Current.Copy!);
        await Tap(Button("Choose B"));
        await Tap(Button("Hold"));
        bot = NewBot();
        Assert.Equal("held", store.Tick(now, list with { Stories = list.Stories[1..] }).Status);
        await bot.Poll();
        await Tap(Button("Release hold"));
        Assert.Equal(list.Stories[1].Key, Current.Lead!.Key);
        await Tap(Button("Hold"));
        Assert.Equal("held", store.Tick(now.AddHours(2), list).Status);
    }
}
