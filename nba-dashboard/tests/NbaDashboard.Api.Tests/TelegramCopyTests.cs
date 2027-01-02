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
        await Open(1);
        await Tap(Button("‹"));
        Assert.EndsWith(":9:words", Button("Words"));
        Assert.Equal("auto", Current.Decision);
        await Tap(Button("›"));
        await Tap(expired);
        Assert.Equal("auto", Current.Decision);
        await Tap(Button("‹"));
        await Tap(Button("Move"));
        await Tap(Button("Brief 1"));
        await Open(10, "Words");
        await Tap(Button("Swap headline"));
        await Tap(Button("Headline"));
        bot = NewBot();
        foreach (var claim in new[] { "Alex Lake scored 51", "Lake had 51 points", "Lake had 50 assists", "Teammates scored 50" })
            await Reply(Asked(), claim);
        Assert.DoesNotContain("51", Current.Copy!.Values.Single().Headline);
        await Reply(Asked(), "Lake · 50");
        await Open(10, "Words");
        await Tap(Button("Intro"));
        await Reply(sent, "  Lake <&> the crowd  ");
        await Open(10);
        await Tap(Button("Make it the lead"));
        await Open(10, "Words");
        await Tap(Button("Add tagline"));
        await Reply(sent, "Lake at the buzzer");
        await Open(10, "Move");
        await Tap(Button("Brief 2"));
        await Open(10);
        await Tap(Button("Make it the lead"));
        var issue = EditionStore.Public(Current, "fictional");
        Assert.Equal(7, issue.ReadingRoom.Length);
        Assert.Equal(10, issue.Stories.Concat(issue.ReadingRoom).Select(s => s.Id).Distinct().Count());
        var print = issue.Stories[0];
        Assert.Equal(("Lake · 50", "Lake at the buzzer", "  Lake <&> the crowd  "), (print.Headline, print.Deck, print.Body[0]));
        await Open(10, "Move");
        await Tap(Button("Take off the page"));
        var room = EditionStore.Public(Current, "fictional").ReadingRoom;
        var moved = Assert.Single(room, story => story.Id == print.Id);
        Assert.Equal(("Lake · 50", "  Lake <&> the crowd  "), (moved.Headline, moved.Deck));
        await Open(10);
        await Tap(Button("Make it the lead"));
        await Open(10, "Words");
        await Tap(Button("Headline"));
        var pending = sent;
        var corrected = ten with { Stories = [.. ten.Stories[..9], sample with
            { GameId = "demo9", Points = 49, Headline = "Alex Lake scored 49" }] };
        store.Tick(now, corrected);
        await Reply(pending, "Lake · 50");
        Assert.Empty(Current.Copy!);
        Assert.Null(Current.Tagline);
        Assert.NotEmpty(Current.History!);
        Assert.Contains("Evidence changed", Caption);
        var published = store.Tick(now.AddMinutes(30), corrected);
        Assert.Equal("published", published.Status);
        Assert.Equal("Alex Lake scored 49", EditionStore.Public(published, "fictional").Stories[0].Headline);
    }

    [Fact]
    public async Task APointsTotalCannotSubstantiateAssists()
    {
        await bot.Poll();
        await Open(2, "Words");
        await Tap(Button("Intro"));
        await Reply(Asked(), "Lake had 51 assists");
        await Reply(Asked(), "Lake had fifty assists");
        await Reply(Asked(), "Lake had a triple-double");
        Assert.Empty(Current.Copy ?? []);
        await Reply(Asked(), "Lake had 51 points");
        Assert.Equal("Lake had 51 points", Current.Copy!.Values.Single().Intro);
    }

    [Fact]
    public async Task ADamagedChatFileStartsOverAndCountsInWordsAreRefused()
    {
        await bot.Poll();
        File.WriteAllText(Path.Combine(dir.FullName, "telegram.json"), "");
        bot = NewBot();
        await bot.Poll();
        await Open(2, "Words");
        await Tap(Button("Intro"));
        foreach (var claim in new[] { "Lake won by two", "Lake made it a tenth straight", "Lake had his greatest night", "Lake led the league" })
            await Reply(Asked(), claim);
        Assert.Empty(Current.Copy ?? []);
        await Reply(Asked(), "Lake made one quiet night loud");
        Assert.Single(Current.Copy!);
    }

    [Fact]
    public async Task PendingIntroCannotFollowNavigationOrReleaseAHold()
    {
        await bot.Poll();
        await Open(1, "Words");
        await Tap(Button("Intro"));
        var prompt = sent;
        await Open(2);
        await Reply(prompt, "A late reply");
        Assert.Empty(Current.Copy!);
        await Tap(Button("Make it the lead"));
        await Tap(Button("Hold"));
        bot = NewBot();
        Assert.Equal("held", store.Tick(now, list with { Stories = list.Stories[1..] }).Status);
        await bot.Poll();
        await Tap(Button("Release hold"));
        Assert.Equal(list.Stories[1].Key, Current.Lead!.Key);
        await Tap(Button("Hold"));
        Assert.Equal("held", store.Tick(now.AddHours(2), list).Status);
    }

    private async Task Open(int number, string? menu = null)
    {
        foreach (var label in new[] { "‹ Back", "Front page" })
            if (Labels.Contains(label)) await Tap(Button(label));
        await Tap(Button(Labels.Single(label => label.StartsWith("See all"))));
        await Tap(Button($"{number}"));
        if (menu != null) await Tap(Button(menu));
    }
}
