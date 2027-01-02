using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Api.Tests;

public partial class TelegramDeskTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LimitedEditionCorrectionRetiresReleaseButton(bool scoreChanged)
    {
        var limited = new Shortlist(list.Edition, "Waiting", [], Reason: "One game pending", Finals: ["AAA 98 · BBB 99"]);
        store.Tick(now, limited);
        await bot.Poll();
        await Tap(Button("Hold"));
        var stale = Button("Release hold");
        var held = Current;
        var before = picture;
        var corrected = scoreChanged
            ? limited with { Finals = ["AAA 97 · BBB 99"] }
            : limited with { Reason = "Two games pending" };
        store.Tick(now, corrected);
        Assert.NotEqual(held.Version, Current.Version);
        Assert.Equal(held.Revision + 1, Current.Revision);
        bot = NewBot();
        await Tap(stale);
        Assert.Equal("hold", Current.Decision);
        Assert.Contains(corrected.Reason!, Caption);
        Assert.Contains("Evidence changed", Caption);
        // The scores are drawn, so a corrected one shows as a different picture.
        Assert.Equal(scoreChanged, !before!.SequenceEqual(picture!));
        store.Tick(now, corrected);
        Assert.Equal(held.Revision + 1, Current.Revision);
        await Tap(Button("Release hold"));
        Assert.Equal("auto", Current.Decision);
    }
}
