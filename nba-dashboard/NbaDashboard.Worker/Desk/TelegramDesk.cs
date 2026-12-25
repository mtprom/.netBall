using System.Net.Http.Json;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Worker.Desk;

// One long-poll consumer per bot. The cron worker is independent of this process.
public sealed class TelegramDesk
{
    private record Session(long Owner, long Offset = 0, DateOnly Date = default, long Card = 0,
        int Page = 0, string Stamp = "", long Prompt = 0);
    private readonly EditionStore store;
    private readonly string path;
    private readonly Func<DateTime> now;
    private readonly Func<string, object, Task<JsonElement>> call;
    private Session state;

    public TelegramDesk(string root, long owner, Func<DateTime> clock, Func<string, object, Task<JsonElement>> api)
    {
        if (owner <= 0) throw new ArgumentOutOfRangeException(nameof(owner));
        store = new(root, EditionSource.Nba);
        path = Path.Combine(root, "telegram.json");
        now = clock;
        call = api;
        state = File.Exists(path) ? JsonSerializer.Deserialize<Session>(File.ReadAllText(path))! : new(owner);
        if (state.Owner != owner) state = new(owner);
    }

    public static async Task<int> Start(string root, Func<DateTime> clock, bool identify)
    {
        var token = File.ReadAllText("/run/secrets/telegram_token").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(token, @"^[0-9]+:[a-zA-Z0-9_-]+$"))
            throw new InvalidDataException("Check Telegram secret format.");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(40) };

        async Task<JsonElement> Call(string method, object body)
        {
            // Never emit request URLs or exceptions containing the bot token.
            using var response = await http.PostAsJsonAsync($"https://api.telegram.org/bot{token}/{method}", body);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (json.TryGetProperty("result", out var result)) return result;
            if (method == "editMessageText" && json.TryGetProperty("description", out var error) &&
                error.GetString()!.Contains("message is not modified")) return default;
            throw new HttpRequestException($"Telegram {method} failed.", null, response.StatusCode);
        }

        if (identify)
        {
            var challenge = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));
            Console.WriteLine($"Within two minutes, send this private message to your new bot: /start {challenge}");
            var until = DateTime.UtcNow.AddMinutes(2);
            long offset = 0;
            while (DateTime.UtcNow < until)
            {
                var updates = await Call("getUpdates", new { offset, timeout = 10, allowed_updates = new[] { "message", "callback_query" } });
                foreach (var u in updates.EnumerateArray())
                {
                    offset = u.GetProperty("update_id").GetInt64() + 1;
                    if (u.TryGetProperty("message", out var m) && m.TryGetProperty("text", out var text) &&
                        text.GetString() == $"/start {challenge}" && m.GetProperty("chat").GetProperty("type").GetString() == "private")
                    {
                        Console.WriteLine($"TELEGRAM_OWNER_ID={m.GetProperty("from").GetProperty("id")}");
                        return 0;
                    }
                }
            }
            throw new InvalidDataException("Pairing expired. Run telegram-id again.");
        }
        if (!long.TryParse(Environment.GetEnvironmentVariable("TELEGRAM_OWNER_ID"), out var owner) || owner <= 0)
            throw new InvalidDataException("Configure TELEGRAM_OWNER_ID.");
        Directory.CreateDirectory(root);
        using var guard = File.Open(Path.Combine(root, ".telegram.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var desk = new TelegramDesk(root, owner, clock, Call);
        while (true)
        {
            try { await desk.Poll(); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException)
            {
                Console.Error.WriteLine($"Telegram unavailable ({ex.GetType().Name}). Retrying in 30 seconds.");
                await Task.Delay(TimeSpan.FromSeconds(30));
            }
        }
    }

    private void Save(Session next)
    {
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(next));
        File.Move(path + ".tmp", path, true);
        state = next;
    }

    public async Task Poll()
    {
        await Refresh();
        var updates = await call("getUpdates", new { offset = state.Offset, timeout = 15, limit = 1,
            allowed_updates = new[] { "message", "callback_query" } });
        foreach (var u in updates.EnumerateArray())
        {
            var id = u.GetProperty("update_id").GetInt64();
            if (id < state.Offset) continue;
            if (u.TryGetProperty("callback_query", out var query)) await Tap(query);
            else if (u.TryGetProperty("message", out var message)) await Reply(message);
            Save(state with { Offset = id + 1 });
            await Refresh();
        }
    }

    private bool Private(JsonElement message, JsonElement sender)
    {
        var chat = message.GetProperty("chat");
        return chat.GetProperty("type").GetString() == "private" &&
            chat.GetProperty("id").GetInt64() == state.Owner && sender.GetProperty("id").GetInt64() == state.Owner;
    }

    private static string Stamp(Edition e, DateTime time) =>
        $"{e.Version}-{e.Revision}-{e.Status}-{(time.Hour < 7 ? "open" : "closed")}";

    private async Task Refresh(bool resend = false)
    {
        var time = now();
        var date = DateOnly.FromDateTime(time);
        var e = store.Read(date);
        if (e == null) return;
        var stamp = Stamp(e, time);
        if (state.Stamp == stamp && !resend) return;
        var fresh = resend || date != state.Date || state.Card == 0;
        var stories = e.List.Stories;
        var lead = Array.IndexOf(stories, e.Lead);
        var page = fresh || state.Page >= stories.Length ? Math.Max(0, lead) : state.Page;
        var rows = new List<object[]>();
        object Button(string text, string action) => new { text, callback_data = $"{stamp}:{page}:{action}" };
        var text = $"Morning Paper · {date:MMM d}\n";
        if (stories.Length == 0)
        {
            var held = e.Decision == "hold";
            text += e.List.Blocker ?? "No NBA games yesterday.";
            text += e.Status == "published" ? "\n\nPublished without a lead story."
                : held ? "\n\nOn hold. Nothing will run."
                : e.List.Blocker == null ? "\n\nThe quiet-day edition runs at 7 AM."
                : "\n\nIf this doesn’t clear, an edition without a lead runs at 8:30 AM.";
            if (time.Hour < 7 && e.Status != "published")
                rows.Add([held ? Button("Reset to auto", "reset") : Button("Hold", "hold")]);
        }
        else
        {
            var story = stories[page];
            var decision = lead < 0 ? "On hold" : $"Lead {(char)('A' + lead)}" + (e.Decision == "auto" ? " · automatic" : "");
            text += $"{decision}  /  {e.Status}\n\n{(char)('A' + page)} · {page + 1} of {stories.Length}\n{story.Headline}\n";
            if (page == lead && e.Tagline != null) text += $"“{e.Tagline}”\n";
            text += $"{story.Result}\nGame {story.GameId}";
            if (stories.Length > 1) rows.Add([Button("‹ Previous", "prev"), Button("Next ›", "next")]);
            if (time.Hour < 7 && e.Status != "published")
            {
                text += "\n\nEdit until 7 AM Chicago time. Changing the lead clears its tagline.";
                if (page != lead) rows.Add([Button($"Choose {(char)('A' + page)}", "pick")]);
                else if (e.Tagline == null) rows.Add([Button("Add tagline", "tag")]);
                else rows.Add([Button("Edit tagline", "tag"), Button("Remove tagline", "clear")]);
                rows.Add([Button("Reset to auto", "reset"), Button("Hold", "hold")]);
            }
            else if (e.Status != "published") text += "\nEditing closed.";
        }
        if (e.List.Note != null) text += $"\n\n{e.List.Note}";
        var markup = new { inline_keyboard = rows };
        var card = state.Card;
        if (fresh)
        {
            var sent = await call("sendMessage", new { chat_id = state.Owner, text, reply_markup = markup });
            card = sent.GetProperty("message_id").GetInt64();
        }
        else
        {
            try { await call("editMessageText", new { chat_id = state.Owner, message_id = card, text, reply_markup = markup }); }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest)
            {
                // The editor may have deleted the card.
                await Refresh(true);
                return;
            }
        }
        Save(state with { Card = card, Date = date, Page = page, Stamp = stamp, Prompt = 0 });
    }

    private async Task Tap(JsonElement query)
    {
        var feedback = "Expired card. Send /desk.";
        try
        {
            if (!query.TryGetProperty("message", out var m) || !Private(m, query.GetProperty("from")) ||
                m.GetProperty("message_id").GetInt64() != state.Card || !query.TryGetProperty("data", out var data)) return;
            var time = now();
            var e = store.Read(DateOnly.FromDateTime(time));
            var parts = data.GetString()!.Split(':');
            if (e == null || parts.Length != 3 || parts[0] != state.Stamp || parts[0] != Stamp(e, time) ||
                parts[1] != state.Page.ToString() || (state.Page >= e.List.Stories.Length && parts[2] is not ("hold" or "reset"))) return;
            var action = parts[2];
            if (action is "next" or "prev")
            {
                var n = e.List.Stories.Length;
                Save(state with { Page = (state.Page + (action == "next" ? 1 : n - 1)) % n, Stamp = "", Prompt = 0 });
                feedback = "Browsing only";
                return;
            }
            if (time.Hour >= 7 || e.Status == "published") return;
            if (action is "pick" or "reset" or "hold")
            {
                store.Choose(time, e.Version, action == "pick" ? ((char)('A' + state.Page)).ToString() : action, e.Revision);
                feedback = action == "hold" ? "Publication held" : "Selection saved";
            }
            else if (e.Lead == e.List.Stories[state.Page] && action == "tag")
            {
                var sent = await call("sendMessage", new { chat_id = state.Owner,
                    text = $"Reply with the public tagline for “{e.Lead.Headline}” (one line, up to 120 characters).",
                    reply_markup = new { force_reply = true } });
                Save(state with { Prompt = sent.GetProperty("message_id").GetInt64() });
                feedback = "Reply to the prompt";
            }
            else if (e.Lead == e.List.Stories[state.Page] && action == "clear")
            {
                store.SetTagline(time, e.Version, e.Revision, null);
                feedback = "Tagline removed";
            }
        }
        catch (InvalidOperationException) { feedback = "Edition changed. Send /desk."; }
        finally
        {
            try { await call("answerCallbackQuery", new { callback_query_id = query.GetProperty("id").GetString(), text = feedback }); }
            catch (HttpRequestException) { /* An expired callback must not block later updates. */ }
        }
    }

    private async Task Reply(JsonElement m)
    {
        if (!m.TryGetProperty("from", out var from) || !Private(m, from) || !m.TryGetProperty("text", out var body)) return;
        var text = body.GetString()!;
        var time = now();
        var e = store.Read(DateOnly.FromDateTime(time));
        if (text is "/desk" or "/start")
        {
            if (e == null) await call("sendMessage", new { chat_id = state.Owner, text = "Waiting for today's shortlist." });
            else await Refresh(true);
            return;
        }
        if (!m.TryGetProperty("reply_to_message", out var reply)) return;
        var feedback = "That prompt expired. Open /desk to edit the current lead.";
        if (e != null && time.Hour < 7 && state.Stamp == Stamp(e, time) && state.Prompt != 0 &&
            state.Prompt == reply.GetProperty("message_id").GetInt64() && e.Lead != null)
        {
            try
            {
                store.SetTagline(time, e.Version, e.Revision, text);
                feedback = "Tagline saved for publication.";
            }
            catch (InvalidOperationException ex) { feedback = ex.Message; }
        }
        await call("sendMessage", new { chat_id = state.Owner, text = feedback });
    }
}
