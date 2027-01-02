using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

public partial class TelegramDeskTests : IDisposable
{
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory();
    private DateTime now = new(2026, 12, 12, 6, 30, 0);
    private readonly EditionStore store;
    private readonly Shortlist list;
    private TelegramDesk bot;
    private int sequence;
    private int sent;
    private object[] updates = [];
    private JsonElement card;
    private int cardId;
    private Edition Current => store.Read(list.Edition)!;

    public TelegramDeskTests()
    {
        store = new(dir.FullName, EditionSource.Fictional);
        var date = DateOnly.FromDateTime(now);
        var (scores, games) = DeskDemo.Fixture(date);
        list = MorningPaper.Select(date, scores, games);
        store.Tick(now, list);
        bot = NewBot();
    }

    public void Dispose() => dir.Delete(true);
    private TelegramDesk NewBot() => new(dir.FullName, 42, () => now, Api);

    private Task<JsonElement> Api(string method, object payload)
    {
        var request = JsonSerializer.SerializeToElement(payload);
        if (method == "getUpdates")
        {
            var result = updates;
            updates = [];
            return Task.FromResult(JsonSerializer.SerializeToElement(result));
        }
        if (method == "sendMessage") sent++;
        if (request.TryGetProperty("reply_markup", out var markup) && markup.TryGetProperty("inline_keyboard", out _))
        {
            card = request;
            if (method == "sendMessage") cardId = sent;
            else Assert.Equal(cardId, request.GetProperty("message_id").GetInt32());
        }
        return Task.FromResult(JsonSerializer.SerializeToElement(new { message_id = sent }));
    }

    private string Button(string label) => card.GetProperty("reply_markup").GetProperty("inline_keyboard")
        .EnumerateArray().SelectMany(row => row.EnumerateArray()).Single(b => b.GetProperty("text").GetString() == label)
        .GetProperty("callback_data").GetString()!;

    private async Task Tap(string data, int sender = 42, string type = "private", int? message = null)
    {
        Assert.InRange(data.Length, 1, 64);
        updates = [new { update_id = ++sequence, callback_query = new { id = "test", from = new { id = sender },
            message = new { message_id = message ?? cardId, chat = new { id = 42, type } }, data } }];
        await bot.Poll();
    }

    private async Task Reply(int prompt, string text, int sender = 42)
    {
        updates = [new { update_id = ++sequence, message = new { from = new { id = sender },
            chat = new { id = 42, type = "private" }, text, reply_to_message = new { message_id = prompt } } }];
        await bot.Poll();
    }

    [Fact]
    public async Task BrowsePickReplyRestartAndPublish()
    {
        await bot.Poll();
        await Tap(Button("Next ›"));
        Assert.Equal("auto", Current.Decision);
        await Tap(Button("Choose B"));
        Assert.Equal("B", Current.Decision);
        await Tap(Button("Add tagline"));
        var prompt = sent;
        bot = NewBot();
        await Reply(prompt, "  The long way home.  ");
        Assert.Equal("  The long way home.  ", Current.Tagline);
        await Reply(prompt, "Duplicate");
        Assert.Equal("  The long way home.  ", Current.Tagline);
        store.Tick(now.AddMinutes(15), list);
        now = now.AddMinutes(30);
        store.Tick(now, list);
        await bot.Poll();
        var file = Path.Combine(dir.FullName, "public", "2026-12-12.json");
        var paper = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(file));
        var lead = paper.GetProperty("stories")[0];
        Assert.Equal("  The long way home.  ", lead.GetProperty("deck").GetString());
        Assert.Equal("Alex Lake scored 51", lead.GetProperty("headline").GetString());
        Assert.DoesNotContain("Add tagline", card.GetRawText());
    }

    [Fact]
    public async Task RejectsOtherEditorsGroupsStaleMessagesAndClosedEdits()
    {
        await bot.Poll();
        var hold = Button("Hold");
        await Tap(hold, sender: 99);
        await Tap(hold, type: "group");
        await Tap(hold, message: 88);
        Assert.Equal("auto", Current.Decision);
        await Tap(hold);
        Assert.Equal("held", Current.Status);
        await Tap(Button("Release hold"));
        await Tap(hold);
        Assert.Equal("auto", Current.Decision);
        var latest = Button("Hold");
        now = now.AddMinutes(30);
        await Tap(latest);
        Assert.Equal("auto", Current.Decision);
    }

    [Fact]
    public async Task OnlyValidReplyToCurrentPromptCanEdit()
    {
        await bot.Poll();
        await Tap(Button("Add tagline"));
        var prompt = sent;
        await Reply(prompt, "Bad", sender: 9);
        await Reply(999, "Wrong prompt");
        await Reply(prompt, "Two\nlines");
        await Reply(prompt, new string('x', 121));
        Assert.Null(Current.Tagline);
        await Reply(prompt, "One");
        await Tap(Button("Edit tagline"));
        await Reply(sent, "Two");
        Assert.Equal("Two", Current.Tagline);
        await Tap(Button("Remove tagline"));
        Assert.Null(Current.Tagline);
        await Tap(Button("Add tagline"));
        await Reply(sent, "For A");
        await Tap(Button("Next ›"));
        Assert.Equal("For A", Current.Tagline);
        await Tap(Button("Choose B"));
        Assert.Null(Current.Tagline);
    }

    [Fact]
    public async Task RefreshingFactsClearsTaglineAndInvalidatesReplies()
    {
        await bot.Poll();
        await Tap(Button("Add tagline"));
        await Reply(sent, "For A");
        await Tap(Button("Edit tagline"));
        var prompt = sent;
        store.Tick(now, list with { Stories = list.Stories[1..] });
        await Reply(prompt, "For the old story");
        Assert.Null(Current.Tagline);
        Assert.Equal("scoring", Current.Lead!.Angle);
    }

    [Fact]
    public async Task AnEditionWithoutStoriesCanBeHeld()
    {
        store.Tick(now, Shortlist.Unconfirmed(list.Edition));
        await bot.Poll();
        Assert.Contains("may run at 8:30 AM", card.GetProperty("text").GetString());
        await Tap(Button("Hold"));
        Assert.Equal("held", Current.Status);
        Assert.Contains("On hold", card.GetProperty("text").GetString());
        await Tap(Button("Release hold"));
        Assert.Equal("auto", Current.Decision);
    }
}
