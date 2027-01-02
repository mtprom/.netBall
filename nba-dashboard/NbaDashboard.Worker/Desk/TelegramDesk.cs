using System.Net.Http.Json;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Worker.Desk;

// One long-poll consumer per bot. The cron worker is independent of this process.
public sealed class TelegramDesk
{
    private record Session(long Owner, long Offset = 0, DateOnly Date = default, long Card = 0,
        int Page = 0, string Stamp = "", long Prompt = 0, string Field = "", string Key = "", long Generation = 0,
        string Screen = "front", bool Photo = false, long[]? Drafts = null, string Seen = "");
    /// <summary>A call that carries a picture. Fields name it "photo", or "attach://photo" inside media.</summary>
    public sealed record Upload(object Fields, byte[] Photo);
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
            using HttpContent content = body is Upload upload ? Form(upload) : JsonContent.Create(body, body.GetType());
            using var response = await http.PostAsync($"https://api.telegram.org/bot{token}/{method}", content);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (json.TryGetProperty("result", out var result)) return result;
            if (method is "editMessageText" or "editMessageMedia" && json.TryGetProperty("description", out var error) &&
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

    public static MultipartFormDataContent Form(Upload upload)
    {
        var form = new MultipartFormDataContent();
        foreach (var field in JsonSerializer.SerializeToElement(upload.Fields).EnumerateObject())
            form.Add(new StringContent(field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString()! : field.Value.GetRawText()), field.Name);
        var photo = new ByteArrayContent(upload.Photo);
        photo.Headers.ContentType = new("image/jpeg");
        form.Add(photo, "photo", "card.jpg");
        return form;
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
            else if (u.TryGetProperty("message", out var message)) await Reply(message, id);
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

    // The prefix redraws today's card after the bot itself changes.
    private static string Stamp(Edition e, DateTime time) =>
        $"picture-{e.Version}-{e.Revision}-{e.Status}-{(time.Hour < 7 ? "open" : "closed")}";

    private static string Seen(Edition e) => $"{e.Version}-{e.Revision}-{e.Status}";

    private async Task Delete(long message)
    {
        // Only tidies the chat. Telegram refuses after two days, or when the editor got there first.
        try { await call("deleteMessage", new { chat_id = state.Owner, message_id = message }); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { }
    }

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
        // Ranks move when the evidence does, so follow the story and not its number.
        var page = fresh ? -1 : Array.FindIndex(stories, s => s.Key == state.Key);
        // Anything but this editor's own change goes back to the front page, where the notice and the stamp are.
        var seen = Seen(e);
        var screen = page < 0 || state.Seen != seen ? "front" : state.Screen;
        page = Math.Max(0, page);
        var generation = state.Generation + 1;
        var open = time.Hour < 7 && e.Status != "published";
        var held = e.Decision == "hold";
        Dictionary<string, object> Button(string label, string action, string? style = null)
        {
            var button = new Dictionary<string, object> { ["text"] = label, ["callback_data"] = $"{generation}:{page}:{action}" };
            if (style != null) button["style"] = style;
            return button;
        }
        var holding = held ? Button("Release hold", "release", "success") : Button("Hold", "hold", "danger");
        var stampText = e.Status == "published" ? "PUBLISHED" : held ? "HELD" : null;
        var rows = new List<object[]>();
        var caption = "";
        string plain;
        Func<byte[]> draw;
        if (stories.Length == 0)
        {
            screen = "front";
            var title = e.List.Blocker ?? "No NBA games yesterday";
            plain = string.Join("\n", [title, .. e.List.Finals ?? []]);
            caption = e.Status == "published" ? "Published without a lead story."
                : held ? "Nothing prints until you release it."
                : e.List.Blocker == null ? "Out at 7:00 AM"
                : "If this doesn’t clear, an edition without a lead may run at 8:30 AM.";
            draw = () => DeskArt.Empty(e, title, stampText);
            if (open) rows.Add([holding]);
        }
        else
        {
            var cards = DeskArt.Cards(e);
            var card = cards[page];
            var copy = e.Copy?.GetValueOrDefault(stories[page].Key);
            var intro = copy?.Intro ?? stories[page].Article?.Summary ?? stories[page].Result;
            var editable = open && !held;
            plain = card.Story.Headline;
            draw = () => DeskArt.Story(card, page, cards.Length, card.Slot == 0 ? e.Tagline : null);
            switch (screen)
            {
                case "all":
                    plain = string.Join("\n", cards.Select((c, i) => $"{i + 1}. {c.Story.Headline}"));
                    draw = () => DeskArt.All(cards);
                    rows.AddRange(cards.Select((_, i) => Button($"{i + 1}", $"s{i}")).Chunk(5));
                    rows.Add([Button("Front page", "front")]);
                    break;
                case "proof":
                    plain = $"{intro}\n{card.Story.ResultText}";
                    draw = () => DeskArt.Proof(card, intro);
                    rows.Add([Button("‹ Back", "story")]);
                    break;
                case "move" when editable:
                    rows.Add([.. new[] { "Lead", "Brief 1", "Brief 2" }.Select((name, i) => (name, i)).Where(x => x.i != card.Slot)
                        .Select(x => Button(x.name, x.i == 0 ? "pick" : $"brief{x.i}"))]);
                    rows.Add(card.Slot < 0 ? [Button("‹ Back", "story")] : [Button("‹ Back", "story"), Button("Take off the page", "off")]);
                    break;
                case "words" when editable:
                    caption = intro;
                    rows.Add([Button("Headline", "headline"), Button("Intro", "intro"), Button("Swap headline", "cycle")]);
                    if (card.Slot == 0)
                        rows.Add(e.Tagline == null ? [Button("Add tagline", "tag")] : [Button("Edit tagline", "tag"), Button("Remove tagline", "clear")]);
                    rows.Add([Button("‹ Back", "story")]);
                    break;
                case "front":
                    var front = cards.Select((c, i) => (c, i)).Where(x => x.c.Slot >= 0).OrderBy(x => x.c.Slot).ToArray();
                    plain = string.Join("\n", front.Select(x => $"{(x.c.Slot == 0 ? "Lead" : $"Brief {x.c.Slot}")}: {x.c.Story.Headline}"));
                    draw = () => DeskArt.Front(e, cards, stampText);
                    caption = e.Status == "published" ? "This is today’s paper."
                        : held ? "Nothing prints until you release it."
                        : e.List.Blocker ?? (open ? "Out at 7:00 AM" : "Editing closed.");
                    rows.Add([.. front.Select(x => Button(DeskArt.Short(x.c.Story), $"s{x.i}"))]);
                    var more = Button($"See all {cards.Length}", "all");
                    rows.Add(open ? [more, holding] : [more]);
                    break;
                default:
                    // Also where an editing menu lands once editing has closed.
                    screen = "story";
                    rows.Add(cards.Length > 1 ? [Button("‹", "prev"), Button("Front page", "front"), Button("›", "next")] : [Button("Front page", "front")]);
                    if (editable && card.Slot != 0) rows.Add([Button("Make it the lead", "pick", "primary")]);
                    rows.Add(editable ? [Button("Words", "words"), Button("Move", "move"), Button("Proof", "proof")] : [Button("Proof", "proof")]);
                    break;
            }
        }
        if (screen == "front")
            caption = string.Join("\n", new[] { caption, e.Notice, e.List.Reason }.Where(line => line != null));
        // A rehearsal is labelled here, so the label stays on every screen.
        if (e.List.Note != null) caption = $"{caption}\n{e.List.Note}".Trim();
        if (caption.Length > 1000) caption = caption[..1000];

        byte[]? picture = null;
        // Words are enough to edit with, so a picture that cannot be drawn never takes the controls away.
        try { picture = draw(); }
        catch (Exception ex) { Console.Error.WriteLine($"Telegram picture failed ({ex.GetType().Name}). Sending words."); }

        var markup = new { inline_keyboard = rows };
        var message = state.Card;
        async Task<long> Send()
        {
            if (picture != null)
            {
                try
                {
                    var shown = await call("sendPhoto", new Upload(new { chat_id = state.Owner, caption, reply_markup = markup }, picture));
                    return shown.GetProperty("message_id").GetInt64();
                }
                // Words are small enough to get through when an upload is not.
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { picture = null; }
            }
            var sent = await call("sendMessage", new { chat_id = state.Owner, link_preview_options = new { is_disabled = true },
                text = $"{plain}\n\n{caption}".Trim(), reply_markup = markup });
            return sent.GetProperty("message_id").GetInt64();
        }
        // Telegram cannot turn a picture back into words.
        if (fresh || picture == null && state.Photo) message = await Send();
        else
        {
            try
            {
                if (picture != null)
                    await call("editMessageMedia", new Upload(new { chat_id = state.Owner, message_id = message,
                        media = new { type = "photo", media = "attach://photo", caption }, reply_markup = markup }, picture));
                else
                    await call("editMessageText", new { chat_id = state.Owner, message_id = message, link_preview_options = new { is_disabled = true },
                        text = $"{plain}\n\n{caption}".Trim(), reply_markup = markup });
            }
            // The editor may have deleted the card.
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest) { message = await Send(); }
            catch (Exception ex) when (picture != null && ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                picture = null;
                message = await Send();
            }
        }
        var (old, prompt) = (state.Date == date && state.Card != message ? state.Card : 0, state.Prompt);
        Save(state with { Card = message, Date = date, Page = page, Stamp = stamp, Prompt = 0, Generation = generation,
            Key = stories.ElementAtOrDefault(page)?.Key ?? "", Screen = screen, Photo = picture != null, Seen = seen, Drafts = null });
        if (old != 0) await Delete(old);
        if (prompt != 0) await Delete(prompt);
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
                parts[1] != state.Page.ToString() || (state.Page >= e.List.Stories.Length && parts[2] is not ("hold" or "release"))) return;
            var action = parts[2];
            var count = e.List.Stories.Length;
            var target = action switch
            {
                "next" => (state.Page + 1) % count,
                "prev" => (state.Page + count - 1) % count,
                ['s', .. var number] when int.TryParse(number, out var n) && n >= 0 && n < count => n,
                "front" or "all" or "story" or "proof" or "move" or "words" => state.Page,
                _ => -1
            };
            if (target >= 0)
            {
                // Browsing changes only the card.
                var screen = action is "front" or "all" or "proof" or "move" or "words" ? action : "story";
                Save(state with { Page = target, Key = e.List.Stories[target].Key, Screen = screen, Stamp = "" });
                feedback = "";
                return;
            }
            if (time.Hour >= 7 || e.Status == "published") return;
            if (action is "release" or "hold")
            {
                var next = store.Choose(time, e.Version, action, e.Revision);
                Save(state with { Seen = Seen(next) });
                feedback = action == "hold" ? "Held" : "Released";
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
                    // Back to the front page, where the change shows.
                    Save(state with { Screen = "front", Stamp = "" });
                    feedback = action switch { "pick" => "New lead", "off" => "Off the page", _ => "Moved" };
                }
                else if (action is "cycle" or "clear")
                {
                    var next = store.Write(time, e.Version, e.Revision, state.Key, action == "clear" ? "tag" : action, null);
                    Save(state with { Seen = Seen(next) });
                    feedback = "Saved";
                }
                else if (action is "headline" or "intro" || action == "tag" && state.Key == e.Lead?.Key)
                {
                    Save(state with { Drafts = null });
                    await Ask(action, $"New {(action == "tag" ? "tagline" : action)} for {DeskArt.Short(DeskArt.Cards(e)[state.Page].Story)}? Reply with one line, up to {Limit(action)} characters.");
                    feedback = "";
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

    private static int Limit(string field) => field switch { "tag" => 120, "intro" => 500, _ => 160 };

    private async Task Ask(string field, string text)
    {
        var old = state.Prompt;
        var sent = await call("sendMessage", new { chat_id = state.Owner, text, reply_markup = new { force_reply = true } });
        Save(state with { Prompt = sent.GetProperty("message_id").GetInt64(), Field = field });
        if (old != 0) await Delete(old);
    }

    private async Task Reply(JsonElement m, long update)
    {
        if (!m.TryGetProperty("from", out var from) || !Private(m, from) || !m.TryGetProperty("text", out var body)) return;
        var text = body.GetString()!;
        var time = now();
        var e = store.Read(DateOnly.FromDateTime(time));
        if (text is "/desk" or "/start")
        {
            if (e == null) await call("sendMessage", new { chat_id = state.Owner, text = "Today’s paper isn’t ready yet. It arrives around 6:30 AM." });
            else await Refresh(true);
            return;
        }
        if (!m.TryGetProperty("reply_to_message", out var reply)) return;
        var feedback = "That one expired. Send /desk for a fresh card.";
        if (e != null && time.Hour < 7 && state.Stamp == Stamp(e, time) && state.Prompt != 0 &&
            state.Prompt == reply.GetProperty("message_id").GetInt64() && state.Date == e.List.Edition &&
            e.List.Stories.ElementAtOrDefault(state.Page)?.Key == state.Key)
        {
            var typed = m.TryGetProperty("message_id", out var own) ? own.GetInt64() : 0;
            long[] drafts = [.. state.Drafts ?? [], typed];
            Edition next;
            try { next = store.Write(time, e.Version, e.Revision, state.Key, state.Field, text); }
            catch (InvalidOperationException ex)
            {
                // Their wording stays in the chat to copy from until a version of it is saved.
                Save(state with { Drafts = drafts });
                await Ask(state.Field, $"{ex.Message}\n\nReply here to try again.");
                return;
            }
            // The redrawn card is the receipt. Only the back of the card prints the intro.
            Save(state with { Screen = state.Field == "intro" ? "proof" : "story", Stamp = "", Drafts = null,
                Seen = Seen(next), Offset = update + 1 });
            foreach (var draft in drafts.Where(id => id != 0)) await Delete(draft);
            return;
        }
        await call("sendMessage", new { chat_id = state.Owner, text = feedback });
    }
}
