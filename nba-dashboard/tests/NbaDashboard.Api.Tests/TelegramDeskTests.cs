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
    private byte[]? picture;
    private bool refusePictures;
    private System.Net.HttpStatusCode refusal = System.Net.HttpStatusCode.BadRequest;
    private readonly List<int> deleted = [];
    private string Caption => (card.TryGetProperty("media", out var media) ? media : card).GetProperty("caption").GetString()!;
    private string[] Labels => card.GetProperty("reply_markup").GetProperty("inline_keyboard").EnumerateArray()
        .SelectMany(row => row.EnumerateArray()).Select(b => b.GetProperty("text").GetString()!).ToArray();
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
        var upload = payload as TelegramDesk.Upload;
        if (upload != null && refusePictures)
            throw refusal == System.Net.HttpStatusCode.OK ? new JsonException("an HTML error page") : new HttpRequestException("refused", null, refusal);
        var request = JsonSerializer.SerializeToElement(upload?.Fields ?? payload);
        if (method == "getUpdates")
        {
            var result = updates;
            updates = [];
            return Task.FromResult(JsonSerializer.SerializeToElement(result));
        }
        if (method is "sendMessage" or "sendPhoto") sent++;
        if (method == "deleteMessage") deleted.Add(request.GetProperty("message_id").GetInt32());
        if (request.TryGetProperty("reply_markup", out var markup) && markup.TryGetProperty("inline_keyboard", out _))
        {
            card = request;
            picture = upload?.Photo;
            if (method is "sendMessage" or "sendPhoto") cardId = sent;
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
        updates = [new { update_id = ++sequence, message = new { message_id = 9000 + sequence, from = new { id = sender },
            chat = new { id = 42, type = "private" }, text, reply_to_message = new { message_id = prompt } } }];
        await bot.Poll();
    }

    [Fact]
    public async Task BrowsePickReplyRestartAndPublish()
    {
        await bot.Poll();
        await Tap(Button("Lake"));
        Assert.Equal("auto", Current.Decision);
        await Tap(Button("Make it the lead"));
        Assert.Equal("B", Current.Decision);
        Assert.Equal("Lake", Labels[0]);
        await Tap(Button("Lake"));
        await Tap(Button("Words"));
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
        Assert.Equal(["Lake", "Rivers", "SEA–ASH", "See all 3"], Labels);
        Assert.Contains("today’s paper", Caption);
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
        await Tap(Button("Rivers"));
        await Tap(Button("Words"));
        await Tap(Button("Add tagline"));
        var prompt = sent;
        await Reply(prompt, "Bad", sender: 9);
        await Reply(999, "Wrong prompt");
        await Reply(prompt, "Two\nlines");
        await Reply(prompt, new string('x', 121));
        Assert.Null(Current.Tagline);
        // A refusal asks again, so only the newest question takes an answer.
        await Reply(prompt, "Old question");
        Assert.Null(Current.Tagline);
        await Reply(prompt = Asked(), "One");
        Assert.Contains(prompt, deleted);
        Assert.Equal(2, deleted.Count(id => id > 9000));
        await Tap(Button("Words"));
        await Tap(Button("Edit tagline"));
        await Reply(sent, "Two");
        Assert.Equal("Two", Current.Tagline);
        await Tap(Button("Words"));
        await Tap(Button("Remove tagline"));
        Assert.Null(Current.Tagline);
        await Tap(Button("Add tagline"));
        await Reply(sent, "For A");
        await Tap(Button("›"));
        Assert.Equal("For A", Current.Tagline);
        await Tap(Button("Make it the lead"));
        Assert.Null(Current.Tagline);
    }

    [Fact]
    public async Task RefreshingFactsClearsTaglineAndInvalidatesReplies()
    {
        await bot.Poll();
        await Tap(Button("Rivers"));
        await Tap(Button("Words"));
        await Tap(Button("Add tagline"));
        await Reply(sent, "For A");
        await Tap(Button("Words"));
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
        Assert.Contains("may run at 8:30 AM", Caption);
        await Tap(Button("Hold"));
        Assert.Equal("held", Current.Status);
        Assert.Contains("Nothing prints", Caption);
        await Tap(Button("Release hold"));
        Assert.Equal("auto", Current.Decision);
    }

    private int Asked() => (int)JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText(Path.Combine(dir.FullName, "telegram.json"))).GetProperty("Prompt").GetInt64();

    [Fact]
    public async Task EveryScreenIsAPictureWithAFewButtons()
    {
        await bot.Poll();
        var cards = sent;
        foreach (var (tap, labels) in new (string, string[])[]
        {
            ("See all 3", ["1", "2", "3", "Front page"]),
            ("2", ["‹", "Front page", "›", "Make it the lead", "Words", "Move", "Proof"]),
            ("Proof", ["‹ Back"]),
            ("‹ Back", ["‹", "Front page", "›", "Make it the lead", "Words", "Move", "Proof"]),
            ("Move", ["Lead", "Brief 2", "‹ Back", "Take off the page"]),
            ("Take off the page", ["Rivers", "SEA–ASH", "See all 3", "Hold"]),
            ("Hold", ["Rivers", "SEA–ASH", "See all 3", "Release hold"]),
            ("Rivers", ["‹", "Front page", "›", "Proof"]),
        })
        {
            await Tap(Button(tap));
            Assert.Equal(labels, Labels);
            Assert.Equal(0xFFD8, picture![0] << 8 | picture[1]);
            Assert.InRange(Caption.Length, 0, 60);
        }
        // All of it happened on one message.
        Assert.Equal(cards, sent);
        await Tap(Button("Front page"));
        await Tap(Button("Release hold"));
        Assert.Equal("Out at 7:00 AM", Caption);
    }

    [Fact]
    public async Task ACorrectionBehindTheSameHeadlineReturnsToTheNotice()
    {
        await bot.Poll();
        await Open(2, "Words");
        await Tap(Button("Intro"));
        await Reply(sent, "The long way home.");
        Assert.Equal(["‹ Back"], Labels);
        var lake = list.Stories[1];
        store.Tick(now, list with { Stories = [list.Stories[0], lake with { Article = lake.Article! with { Summary = "Corrected." } }, list.Stories[2]] });
        await bot.Poll();
        Assert.Empty(Current.Copy!);
        Assert.Contains("See all 3", Labels);
        Assert.Contains("Evidence changed", Caption);
    }

    [Fact]
    public async Task RefusedWordsForOneStoryOutliveAnEditToAnother()
    {
        await bot.Poll();
        await Open(2, "Words");
        await Tap(Button("Headline"));
        await Reply(sent, "Lake had 99 points");
        var refused = 9000 + sequence;
        await Open(1, "Words");
        await Tap(Button("Intro"));
        await Reply(sent, "The long way home.");
        Assert.DoesNotContain(refused, deleted);
        Assert.Contains(9000 + sequence, deleted);
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.BadRequest)]
    [InlineData(System.Net.HttpStatusCode.OK)]
    [InlineData(System.Net.HttpStatusCode.BadGateway)]
    public async Task WordsStayEditableWhenPicturesFail(System.Net.HttpStatusCode status)
    {
        refusal = status;
        refusePictures = true;
        await bot.Poll();
        Assert.Contains("Lead: Sam Rivers", card.GetProperty("text").GetString());
        await Tap(Button("Lake"));
        await Tap(Button("Make it the lead"));
        Assert.Equal("B", Current.Decision);
        refusePictures = false;
        await Tap(Button("See all 3"));
        Assert.NotNull(picture);
        var old = cardId;
        refusePictures = true;
        await Tap(Button("2"));
        Assert.Null(picture);
        Assert.NotEqual(old, cardId);
        Assert.Contains(old, deleted);
    }

    [Fact]
    public async Task IntroEditsShowOnTheBackAndNavigationDropsTheQuestion()
    {
        await bot.Poll();
        await Tap(Button("Lake"));
        await Tap(Button("Words"));
        await Tap(Button("Intro"));
        await Reply(sent, "The long way home.");
        Assert.Equal("The long way home.", Current.Copy!.Values.Single().Intro);
        Assert.Equal(["‹ Back"], Labels);
        await Tap(Button("‹ Back"));
        await Tap(Button("Words"));
        await Tap(Button("Headline"));
        var question = sent;
        await Tap(Button("‹ Back"));
        Assert.Contains(question, deleted);
        await Reply(question, "Too late");
        Assert.Null(Current.Copy!.Values.Single().Headline);
    }

    [Fact]
    public async Task UploadsNameThePictureTheWayTelegramReadsIt()
    {
        using var form = TelegramDesk.Form(new(new { chat_id = 42, media = new { media = "attach://photo" }, caption = "Out" }, [1, 2]));
        var parts = form.ToDictionary(p => p.Headers.ContentDisposition!.Name!.Trim('"'));
        Assert.Equal("42", await parts["chat_id"].ReadAsStringAsync());
        Assert.Equal("Out", await parts["caption"].ReadAsStringAsync());
        Assert.Equal("""{"media":"attach://photo"}""", await parts["media"].ReadAsStringAsync());
        Assert.Equal([1, 2], await parts["photo"].ReadAsByteArrayAsync());
    }

    [Fact]
    public void CardsUseTheSiteTeamColors()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder.FullName, "nba-frontend"))) folder = folder.Parent!;
        var site = System.Text.RegularExpressions.Regex.Matches(
            File.ReadAllText(Path.Combine(folder.FullName, "nba-frontend", "src", "data", "teams.ts")),
            """(\d{10}): \{ primary: "(#\w+)", secondary: "(#\w+)" \}""")
            .ToDictionary(m => int.Parse(m.Groups[1].Value), m => (m.Groups[2].Value, m.Groups[3].Value));
        Assert.Equal(30, site.Count);
        Assert.Equal(site, DeskArt.Teams);
    }
}
