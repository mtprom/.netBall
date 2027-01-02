using System.Net.Http.Json;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Worker.Desk;

// One long-poll consumer per bot. The cron worker is independent of this process.
public sealed class TelegramDesk
{
    private record Session(long Owner, long Offset = 0, DateOnly Date = default, long Card = 0,
        int Page = 0, string Stamp = "", long Prompt = 0, string Field = "", string Key = "", long Generation = 0);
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
        // Only the chat position is kept here. Losing it costs a repeated card, never an edit.
        try { state = File.Exists(path) ? JsonSerializer.Deserialize<Session>(File.ReadAllText(path)) ?? new(owner) : new(owner); }
        catch (JsonException) { state = new(owner); }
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
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidDataException)
            {
                Console.Error.WriteLine($"Telegram unavailable ({ex.GetType().Name}). Retrying in 30 seconds.");
                await Task.Delay(TimeSpan.FromSeconds(30));
            }
        }
    }

    private void Save(Session next)
    {
        using (var file = File.Create(path + ".tmp"))
        {
            JsonSerializer.Serialize(file, next);
            file.Flush(flushToDisk: true);
        }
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
        var generation = state.Generation + 1;
        var rows = new List<object[]>();
        object Button(string text, string action) => new { text, callback_data = $"{generation}:{page}:{action}" };
        var text = $"Morning Paper · {date:MMM d}\n";
        if (stories.Length == 0)
        {
            var held = e.Decision == "hold";
            text += e.List.Blocker ?? "No NBA games yesterday.";
            text += e.Status == "published" ? "\n\nPublished without a lead story."
                : held ? "\n\nOn hold. Nothing will run."
                : e.List.Blocker == null ? "\n\nThe quiet-day edition is scheduled for 7 AM."
                : "\n\nIf this doesn’t clear, an edition without a lead may run at 8:30 AM.";
            if (time.Hour < 7 && e.Status != "published")
                rows.Add([held ? Button("Release hold", "release") : Button("Hold", "hold")]);
        }
        else
        {
            var story = stories[page];
            var slot = Array.FindIndex(e.Front, s => s.Key == story.Key);
            var copy = e.Copy?.GetValueOrDefault(story.Key);
            var headline = copy?.Headline ?? story.Headline;
            var intro = copy?.Intro ?? story.Article?.Summary ?? story.Result;
            var position = slot switch { 0 => "Lead", -1 => "Reading Room", _ => $"Brief {slot}" };
            text += $"{e.Status} · Automatic lead A · {position}\n{(char)('A' + page)} · {page + 1} of {stories.Length}\n{headline}\n";
            if (page == lead && e.Tagline != null) text += $"“{e.Tagline}”\n";
            text += $"{intro}\n{story.Result} · Game {story.GameId}\n";
            text += story.Article?.SeasonChecked == true ? "Season log checked" : "Box score only";
            if (story.Points != null) text += $" · {story.Player} {story.Points} points";
            if (stories.Length > 1) rows.Add([Button("‹ Previous", "prev"), Button("Next ›", "next")]);
            if (time.Hour < 7 && e.Status != "published")
            {
                text += "\n\nEdit until 7 AM Chicago time.";
                if (e.Decision == "hold") rows.Add([Button("Release hold", "release")]);
                else
                {
                    if (page != lead) rows.Add([Button($"Choose {(char)('A' + page)}", "pick")]);
                    rows.Add([Button("Brief 1", "brief1"), Button("Brief 2", "brief2"), Button("Demote", "off")]);
                    rows.Add([Button("Next headline", "cycle"), Button("Edit headline", "headline"), Button("Edit intro", "intro")]);
                    if (page == lead)
                        rows.Add(e.Tagline == null ? [Button("Add tagline", "tag")] :
                            [Button("Edit tagline", "tag"), Button("Remove tagline", "clear")]);
                    rows.Add([Button("Hold", "hold")]);
                }
            }
            else if (e.Status != "published") text += "\nEditing closed.";
        }
        if (e.Notice != null) text += $"\n{e.Notice}";
        if (e.List.Reason != null) text += $"\n{e.List.Reason}";
        if (e.List.Finals is { Length: > 0 } finals)
            text += "\n" + string.Join("\n", finals);
        if (e.List.Note != null) text += $"\n\n{e.List.Note}";
        var markup = new { inline_keyboard = rows };
        var card = state.Card;
        if (fresh)
        {
            var sent = await call("sendMessage", new { chat_id = state.Owner, link_preview_options = new { is_disabled = true }, text, reply_markup = markup });
            card = sent.GetProperty("message_id").GetInt64();
        }
        else
        {
            try { await call("editMessageText", new { chat_id = state.Owner, message_id = card, link_preview_options = new { is_disabled = true }, text, reply_markup = markup }); }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest)
            {
                // The editor may have deleted the card.
                await Refresh(true);
                return;
            }
        }
        Save(state with { Card = card, Date = date, Page = page, Stamp = stamp, Prompt = 0, Generation = generation, Key = stories.ElementAtOrDefault(page)?.Key ?? "" });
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
            if (e == null || parts.Length != 3 || parts[0] != state.Generation.ToString() || state.Stamp != Stamp(e, time) || state.Date != e.List.Edition ||
                parts[1] != state.Page.ToString() || (state.Page >= e.List.Stories.Length && parts[2] is not ("hold" or "reset" or "release"))) return;
            var action = parts[2];
            if (action is "next" or "prev")
            {
                var n = e.List.Stories.Length;
                Save(state with { Page = (state.Page + (action == "next" ? 1 : n - 1)) % n, Stamp = "", Prompt = 0 });
                feedback = "Browsing only";
                return;
            }
            if (time.Hour >= 7 || e.Status == "published") return;
            if (action is "release" or "hold")
            {
                store.Choose(time, e.Version, action, e.Revision);
                feedback = action == "hold" ? "Publication held" : "Selection saved";
            }
            else if (e.Decision != "hold" && state.Key == e.List.Stories[state.Page].Key)
            {
                if (action is "pick" or "brief1" or "brief2" or "off")
                {
                    var slot = action switch
                    {
                        "pick" => EditionStore.StorySlot.Lead,
                        "brief1" => EditionStore.StorySlot.FirstBrief,
                        "brief2" => EditionStore.StorySlot.SecondBrief,
                        _ => EditionStore.StorySlot.OffPage
                    };
                    store.Move(time, e.Version, e.Revision, state.Key, slot);
                    feedback = "Placement saved";
                }
                else if (action is "cycle" or "clear")
                {
                    store.Write(time, e.Version, e.Revision, state.Key, action == "clear" ? "tag" : action, null);
                    feedback = "Copy updated";
                }
                else if (action is "headline" or "intro" || action == "tag" && state.Key == e.Lead?.Key)
                {
                    var field = action == "tag" ? "tagline" : action;
                    var sent = await call("sendMessage", new { chat_id = state.Owner,
                        text = $"Reply with the public {field} for story {(char)('A' + state.Page)}. One line, up to {(action == "tag" ? 120 : action == "intro" ? 500 : 160)} UTF-16 units.",
                        reply_markup = new { force_reply = true } });
                    Save(state with { Prompt = sent.GetProperty("message_id").GetInt64(), Field = action });
                    feedback = "Reply to the prompt";
                }
            }
        }
        catch (InvalidOperationException ex) { feedback = ex.Message; }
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
            state.Prompt == reply.GetProperty("message_id").GetInt64() && state.Date == e.List.Edition &&
            e.List.Stories.ElementAtOrDefault(state.Page)?.Key == state.Key)
        {
            try
            {
                store.Write(time, e.Version, e.Revision, state.Key, state.Field, text);
                feedback = "Copy saved.";
            }
            catch (InvalidOperationException ex) { feedback = ex.Message; }
        }
        await call("sendMessage", new { chat_id = state.Owner, text = feedback });
    }
}
