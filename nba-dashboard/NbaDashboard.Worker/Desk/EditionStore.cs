using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Worker.Desk;

public record StoryCopy(string? Headline = null, string? Intro = null);
public record CopyEvent(string Key, string Field, string? Text, long Revision);

public record Edition(Shortlist List, string Version, string Decision, string Status,
    string? Tagline = null, long Revision = 0, string[]? Placement = null,
    Dictionary<string, string>? SavedTaglines = null, Dictionary<string, StoryCopy>? Copy = null,
    CopyEvent[]? History = null, string? Notice = null)
{
    public static string DraftStatus(Shortlist list, string decision) =>
        decision == "hold" ? "held" : list.Blocker == null ? "ready" : "waiting";

    [System.Text.Json.Serialization.JsonIgnore]
    public Story[] Front
    {
        get
        {
            if (Placement != null)
                return Placement.Select(id => List.Stories.Single(s => s.Key == id)).ToArray();
            // Older drafts stored only the selected letter.
            var index = Decision is "auto" or "hold" ? 0 : Decision[0] - 'A';
            var selected = List.Stories.ElementAtOrDefault(index);
            return List.Stories.OrderByDescending(s => ReferenceEquals(s, selected)).Take(3).ToArray();
        }
    }

    public Story? Lead => Decision == "hold" ? null : Front.FirstOrDefault();
}

// One Linux host. Only the public subdirectory is mounted into the frontend. Source is printed in
// every published file, and the public page refuses anything that is not EditionSource.Nba.
public class EditionStore(string root, string source)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private string Draft(DateOnly date) => Path.Combine(root, $"{date:yyyy-MM-dd}.json");
    private string Published(DateOnly date) => Path.Combine(root, "public", $"{date:yyyy-MM-dd}.json");

    // From here an edition without a lead is published too, because no later run will do much better.
    public static readonly TimeSpan LastCall = new(8, 30, 0);

    internal static string PrintedId(Shortlist list, Story s) =>
        FormattableString.Invariant($"{list.Edition:yyyy-MM-dd}-{s.GameId}-{s.Angle}-{s.PlayerId ?? s.TeamId}");

    // Everything a reader may see. The lead comes first and the other picks keep their order.
    public static PublishedEdition Public(Edition edition, string source, bool reconstructed = false, bool archive = false)
    {
        var list = edition.List;
        var stories = edition.Decision == "hold" ? [] : edition.Front;
        string Id(Story s) => PrintedId(list, s);
        PublishedStory Print(Story story, int place)
        {
            var article = story.Article;
            var copy = list.Stories.Any(s => ReferenceEquals(s, story)) ? edition.Copy?.GetValueOrDefault(story.Key) : null;
            var intro = copy?.Intro ?? article?.Summary;
            // An editor's tagline takes the summary's place, and the summary opens the article.
            var tagline = place == 0 ? edition.Tagline : null;
            string[] summary = intro == null ? [] : [intro];
            var graphic = story.Angle switch { "career-high" or "season-high" => "breakout", "slump" => "drop", "streak" => "run", _ => null };
            return new(Id(story), article?.Place ?? "", copy?.Headline ?? story.Headline, tagline ?? intro ?? "",
                [.. tagline == null ? [] : summary, .. article?.Body ?? []], article?.Game, story.Result, story.GameId,
                story.TeamId, story.PlayerId, story.Player,
                story.Figure ?? (story.Points is { } points ? new(points.ToString(CultureInfo.InvariantCulture), "Points")
                    : story.Angle == "finish" ? new("1", "Point margin") : null),
                story is { Points: { } own, Teammates: { } rest } ? [new(story.Player ?? "Featured player", own), new("Teammates", rest)] : null,
                graphic != null && story.Scores is { } scores ? new(graphic, scores) : null, article?.Evidence,
                // A game from an earlier year has nothing to do with last night, even with the same team.
                ReferenceEquals(story, list.OnThisDay) ? [] : stories.Where(s => !ReferenceEquals(s, story) && (s.GameId == story.GameId || (s.TeamId != null && s.TeamId == story.TeamId))).Select(Id).ToArray(),
                source == EditionSource.Fictional ? ["Fictional sample data."] : archive ? ["Moore v570 player and team box scores, checked against Walsh v238 finals."] : article == null ? []
                    : [article.SeasonChecked || reconstructed ? "NBA box scores, checked against the NBA’s season player log."
                        : "NBA box score, checked against the final score.",
                        .. story.LastTime == null ? Array.Empty<string>() : ["Last time: every regular-season game in between, checked against the NBA’s season player logs."]],
                story.LastTime);
        }
        // A team whose story is already in the paper has no second copy here, whatever its angle.
        var told = stories.Concat(list.Stories).Select(s => s.Key).ToHashSet();
        var printed = stories.Select(Id).ToHashSet();
        var room = edition.Decision == "hold" ? [] : list.Stories.Where(s => printed.Add(Id(s))).ToArray();
        var limited = list.Reason != null || list.Schedule == EditionSchedule.Unconfirmed;
        return new(PublishedEdition.Schema, source, list.Edition, list.Edition.AddDays(-1), edition.Version,
            limited ? "limited" : "complete", list.Schedule, list.Reason, reconstructed, list.Note,
            stories.Select(Print).ToArray(), list.Finals ?? [], list.OnThisDay is { } past ? Print(past, 1) : null,
            list.Teams?.Where(s => !printed.Contains(Id(s)) && (edition.Decision == "hold" || !told.Contains(s.Key))).Select(s => Print(s, 1)).ToArray(),
            room.Select(s => Print(s, 1)).ToArray());
    }

    // Names what an editor chose from. It covers the claims and not the file's layout, so adding a
    // field to a story cannot look like new evidence.
    public static string VersionOf(Shortlist list) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            claims = ClaimsVersion(list), list.Reason, finals = list.Finals ?? [], list.Note
        }, Json)))[..16];

    // Pre-copy drafts used this fingerprint before the score strip was versioned.
    internal static string ClaimsVersion(Shortlist list) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            list.Edition, list.Blocker, list.Schedule,
            stories = list.Stories.Select(Claim)
        }, Json)))[..16];

    private sealed record Claimed(string GameId, string Angle, int? PlayerId, int? Points, int? Teammates, string Headline, string Result);
    private static Claimed Claim(Story s) => new(s.GameId, s.Angle, s.PlayerId, s.Points, s.Teammates, s.Headline, s.Result);

    // Rank and the "last time" sentence are not part of what an editor wrote about.
    private static string Evidence(Story story) => JsonSerializer.Serialize(story with { Priority = 0, LastTime = null });

    // Compares the lists themselves. A draft saved by an earlier release has an older kind of version.
    private static bool Same(Edition draft, Shortlist list)
    {
        // The earliest drafts had no score strip to correct.
        var previous = draft.List.Finals == null && draft.Version != VersionOf(draft.List)
            ? draft.List with { Finals = list.Finals }
            : draft.List;
        return VersionOf(previous) == VersionOf(list);
    }

    // Season stories can arrive after an editor has chosen from a shorter list. That is not new
    // evidence against the choice, so keep the list the editor saw instead of holding the paper.
    // Words an editor wrote count as a choice too. The note is added later and is not part of either list.
    public static Shortlist KeepChoice(Edition? draft, Shortlist ranked, params Shortlist[] lesser) =>
        draft != null && (draft.Decision != "auto" || draft.Tagline != null || draft.Copy is { Count: > 0 } || draft.SavedTaglines is { Count: > 0 }) &&
        !Same(draft, ranked with { Note = draft.List.Note }) ? lesser.FirstOrDefault(l => Same(draft, l with { Note = draft.List.Note })) ?? ranked : ranked;

    private FileStream Lock()
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, ".lock");
        var timer = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex)
            {
                if (timer.Elapsed >= TimeSpan.FromSeconds(2))
                    throw new IOException("Cannot acquire edition lock. Check storage and retry.", ex);
                Thread.Sleep(25);
            }
        }
    }

    private static void Save(string path, object value, bool replace)
    {
        var tmp = path + ".tmp";
        // On disk before the rename, or a power cut could leave an empty edition that stops every retry.
        using (var file = File.Create(tmp))
        {
            JsonSerializer.Serialize(file, value, Json);
            file.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, replace);
    }

    public PublishedEdition? Release(DateOnly date) => LoadRelease(date, source);

    private PublishedEdition? LoadRelease(DateOnly date, string? expectedSource)
    {
        var path = Published(date);
        var error = $"Invalid public edition for {date:yyyy-MM-dd}. Stop retries and restore the verified release.";
        PublishedEdition? issue;
        try
        {
            issue = JsonSerializer.Deserialize<PublishedEdition>(File.ReadAllText(path), Json);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (JsonException ex) { throw new InvalidDataException(error, ex); }

        if (issue == null || issue.Edition != date || issue.GameDate != date.AddDays(-1) ||
            issue.Source is not (EditionSource.Nba or EditionSource.Fictional) ||
            expectedSource != null && issue.Source != expectedSource || issue.SchemaVersion != PublishedEdition.Schema ||
            issue.Status is not ("complete" or "limited") || string.IsNullOrWhiteSpace(issue.Version) ||
            issue.Schedule is not (EditionSchedule.Played or EditionSchedule.ConfirmedEmpty or EditionSchedule.Unconfirmed) ||
            issue.Stories == null || issue.Stories.Any(InvalidStory) ||
            issue.Finals == null || issue.Finals.Any(string.IsNullOrWhiteSpace) ||
            issue.TeamStories?.Any(InvalidStory) == true ||
            // Files published before the Reading Room picks were added have none.
            issue.ReadingRoom?.Any(InvalidStory) == true ||
            issue.OnThisDay is { } past && InvalidStory(past))
            throw new InvalidDataException(error);
        return issue;
    }

    private static bool InvalidStory(PublishedStory? story) =>
        story == null || string.IsNullOrWhiteSpace(story.Id) || string.IsNullOrWhiteSpace(story.GameId) ||
        string.IsNullOrWhiteSpace(story.Headline) || story.Place == null || story.Deck == null ||
        story.ResultText == null || story.Body == null || story.Body.Any(line => line == null) ||
        story.Split?.Any(part => part == null || part.Label == null) == true ||
        story.Art is { } art && (art.Graphic == null || art.Scores == null) ||
        story.Figure is { } figure && (figure.Value == null || figure.Label == null) ||
        story.Game is { } game && (game.Id == null || game.Status == null || game.GameDate == default) ||
        story.Evidence is { } proof && (proof.Title == null || proof.Sample == null ||
            proof.Columns == null || proof.Columns.Any(column => column == null) ||
            proof.Rows == null || proof.Rows.Any(row => row == null || row.Length != proof.Columns.Length ||
                row.Any(cell => cell == null))) ||
        story.Related == null || story.Related.Any(string.IsNullOrWhiteSpace) ||
        story.Sources == null || story.Sources.Any(string.IsNullOrWhiteSpace);

    public Edition? Read(DateOnly date) => Read(date, LoadRelease(date, null));

    private Edition? Read(DateOnly date, PublishedEdition? release)
    {
        if (!File.Exists(Draft(date))) return null;
        Edition draft;
        // It may have held the paper, so an unreadable draft stops publication instead of starting over.
        try { draft = JsonSerializer.Deserialize<Edition>(File.ReadAllText(Draft(date)), Json) ?? throw new JsonException(); }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid private draft for {date:yyyy-MM-dd}. Move it aside to start over.", ex);
        }
        return release != null ? draft with { Status = "published" } : draft;
    }

    public Edition Choose(DateTime local, string version, string action, long? revision = null) =>
        Edit(local, version, revision, draft =>
        {
            if (action is not ("hold" or "reset" or "release") &&
                (action.Length != 1 || action[0] < 'A' || action[0] >= 'A' + draft.List.Stories.Length))
                throw new InvalidOperationException("Use a listed letter, hold or reset.");
            if (action == "hold") return draft with { Decision = "hold", Status = "held" };
            if (action == "release" && draft.Decision == "hold")
            {
                var restored = draft.Placement is { Length: > 0 } ? Letter(draft.List, draft.Placement[0]) : "auto";
                return draft with { Decision = restored, Status = Edition.DraftStatus(draft.List, restored) };
            }
            if (action == "reset")
                return draft with { Decision = "auto", Status = Edition.DraftStatus(draft.List, "auto"),
                    Placement = null, Tagline = null, SavedTaglines = null };
            if (draft.Decision == "hold" || action == "release") throw new InvalidOperationException("Check hold status first.");
            return Place(draft, draft.List.Stories[action[0] - 'A'].Key, StorySlot.Lead);
        });

    public enum StorySlot { Lead, FirstBrief, SecondBrief, OffPage }

    public Edition Move(DateTime local, string version, long revision, string key, StorySlot slot) =>
        Edit(local, version, revision, draft =>
        {
            if (draft.Decision == "hold") throw new InvalidOperationException("Release the hold first.");
            return Place(draft, key, slot);
        });

    private static Edition Place(Edition draft, string key, StorySlot slot)
    {
        var stories = draft.List.Stories;
        if (!Enum.IsDefined(slot) || !stories.Any(s => s.Key == key))
            throw new InvalidOperationException("Use a listed story and slot.");
        var front = draft.Front.Select(s => s.Key).Where(id => id != key).ToList();
        if (slot != StorySlot.OffPage)
            front.Insert(Math.Min((int)slot, front.Count), key);
        if (front.Count == 0) throw new InvalidOperationException("Choose a replacement lead first.");
        var decision = ((char)('A' + Array.FindIndex(stories, s => s.Key == front[0]))).ToString();
        var next = draft with { Placement = front.Take(3).ToArray(), Decision = decision,
            Status = Edition.DraftStatus(draft.List, decision) };
        var saved = new Dictionary<string, string>(draft.SavedTaglines ?? []);
        if (draft.Tagline != null && draft.Front.FirstOrDefault() is { } previous)
            saved[previous.Key] = draft.Tagline;
        return next with { Tagline = saved.GetValueOrDefault(front[0]), SavedTaglines = saved };
    }

    public Edition SetTagline(DateTime local, string version, long revision, string? text) =>
        Write(local, version, revision, null, "tag", text);

    public Edition Write(DateTime local, string version, long revision, string? key, string field, string? text) =>
        SaveCopy(local, version, revision, key, field, text, false);

    // The synthetic demo supplies its own fictional previous high outside the box score.
    internal Edition SetDemoTagline(DateTime local, Edition draft, string text) =>
        SaveCopy(local, draft.Version, draft.Revision, null, "tag", text, source == EditionSource.Fictional);

    private Edition SaveCopy(DateTime local, string version, long revision, string? key, string field,
        string? text, bool fixture) =>
        Edit(local, version, revision, draft =>
        {
            if (draft.Decision == "hold") throw new InvalidOperationException("Release the hold first.");
            var story = key == null ? draft.Lead : draft.List.Stories.SingleOrDefault(s => s.Key == key);
            if (story == null) throw new InvalidOperationException("Select a story first.");
            if (field == "cycle")
            {
                field = "headline";
                var alternative = story.Player != null && story.Points != null
                    ? $"{story.Player} · {story.Points} {(story.Points == 1 ? "point" : "points")}" : story.Result;
                text = draft.Copy?.GetValueOrDefault(story.Key)?.Headline == alternative ? story.Headline : alternative;
            }
            else if (text != null && !fixture) CheckCopy(story, field, text);
            else if (field != "tag") throw new InvalidOperationException("Reply with text.");

            var history = new CopyEvent(story.Key, field, text, draft.Revision + 1);
            draft = draft with { History = [.. draft.History ?? [], history] };
            if (field == "tag")
            {
                if (story.Key != draft.Lead?.Key) throw new InvalidOperationException("Choose the lead first.");
                var saved = new Dictionary<string, string>(draft.SavedTaglines ?? []);
                if (text == null) saved.Remove(story.Key);
                else saved[story.Key] = text;
                return draft with { Tagline = text, SavedTaglines = saved };
            }
            var copy = new Dictionary<string, StoryCopy>(draft.Copy ?? []);
            var current = copy.GetValueOrDefault(story.Key) ?? new StoryCopy();
            copy[story.Key] = field == "headline" ? current with { Headline = text } : current with { Intro = text };
            return draft with { Copy = copy };
        });

    private static void CheckCopy(Story story, string field, string text)
    {
        int limit = field switch { "headline" => 160, "intro" => 500, "tag" => 120,
            _ => throw new InvalidOperationException("Unknown field.") };
        if (string.IsNullOrWhiteSpace(text) || text.Length > limit ||
            text.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            throw new InvalidOperationException($"Use one line of 1–{limit} UTF-16 units.");
        // A team score or a previous game can contain the same number as a player stat.
        // Accept complete scoring statements, keeping unnumbered editorial prose free-form.
        if (text.Any(char.IsNumber) || Regex.IsMatch(text,
            @"(?ix)\b(assists?|ast|rebounds?|reb|boards?|steals?|blocks?|turnovers?|minutes?|points?|pts?|
                double[ -]double|triple[ -]double|quadruple[ -]double|dimes?|threes?|percent|
                by[ ](one|two)|(one|two)[ -]points?|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|\w+teenth|\w+tieth|
                zero|three|four|five|six|seven|eight|nine|ten|eleven|twelve|\w+teen|twenty|thirty|forty|
                fifty|sixty|seventy|eighty|ninety|hundred)\b"))
        {
            if (text == story.Headline || text == story.Result || text == story.Article?.Summary) return;
            if (story.Player is { Length: > 0 } player && story.Points is { } points)
            {
                var surname = player.Split(' ').Last(part => !Regex.IsMatch(part, @"^(Jr\.?|Sr\.?|II|III|IV)$"));
                var subject = $"(?:{Regex.Escape(player)}|{Regex.Escape(surname)})";
                var total = points.ToString(CultureInfo.InvariantCulture);
                var scoring = $@"{subject}(?:\s+(?:scored|scores|dropped|posted|put up|puts up)|\s*·)\s+{total}(?:\s+(?:points?|pts))?";
                var explicitPoints = $@"{subject}\s+(?:had|with)\s+{total}\s+(?:points|pts)";
                if (Regex.IsMatch(text.Trim(), $@"\A(?:{scoring}|{explicitPoints})[.!]?\z",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return;
            }
            throw new InvalidOperationException($"Check the player, statistic and total. Try “{story.Headline}”.");
        }

        var proof = $"{story.Headline} {story.Player} {story.Result} {story.Article?.Summary}";
        foreach (Match match in Regex.Matches(text,
            @"[\p{L}\p{M}\p{N}]+(?:[./:–-]\p{N}+)*%?"))
        {
            var word = match.Value;
            if (char.IsUpper(word[0]) && word.Length > 1 ||
                Regex.IsMatch(word,
                    @"(?i)^(first|last|best|worst|only|ever|most|least|top|record|career|season|historic|highest|lowest|greatest|biggest|largest|smallest|league|history|since|today|yesterday|tomorrow|all|never|longest|shortest|monday|tuesday|wednesday|thursday|friday|saturday|sunday)$"))
            {
                if (Regex.IsMatch(proof, @"(?<![\p{L}\p{N}])" +
                    Regex.Escape(word) + @"(?![\p{L}\p{N}])",
                    RegexOptions.IgnoreCase)) continue;
                if (match.Index == 0 && new[] { "The","A","An","One","Two","For","Keep","Original","Still","What","In","On" }.Contains(word)) continue;
                throw new InvalidOperationException($"Check ‘{word}’ against the verified card. Try “{story.Headline}”.");
            }
        }
    }

    private static string Letter(Shortlist list, string key) =>
        ((char)('A' + Array.FindIndex(list.Stories, story => story.Key == key))).ToString();

    private Edition Edit(DateTime local, string version, long? revision, Func<Edition, Edition> edit)
    {
        using var guard = Lock();
        var date = DateOnly.FromDateTime(local);
        var draft = Read(date) ?? throw new InvalidOperationException("No edition today.");
        if (draft.Status == "published" || local.Hour >= 7 || draft.Version != version ||
            (revision.HasValue && revision != draft.Revision))
            throw new InvalidOperationException("Closed or stale edition. Refresh the card.");
        var next = edit(draft) with { Revision = draft.Revision + 1 };
        Save(Draft(date), next, true);
        return next;
    }

    public Edition Tick(DateTime local, Shortlist list, bool scheduled = false) =>
        Tick(() => local, list, scheduled);

    public Edition Tick(Func<DateTime> clock, Shortlist list, bool scheduled)
    {
        using var guard = Lock();
        var local = clock();
        var date = DateOnly.FromDateTime(local);
        if (date != list.Edition) throw new InvalidOperationException("Wrong edition date.");
        var release = Release(date);
        var old = Read(date, release);
        if (release != null) return old ??
            throw new InvalidDataException("Published edition has no private draft. Restore the matching draft.");
        var changed = old != null && !Same(old, list);
        var decision = old?.Decision ?? "auto";
        var placement = old?.Placement;
        var saved = new Dictionary<string, string>(old?.SavedTaglines ?? []);
        var copy = new Dictionary<string, StoryCopy>(old?.Copy ?? []);
        var notice = changed ? "Evidence changed. Review the updated edition." : old?.Notice;
        if (old != null)
        {
            if (old.Tagline != null && old.Front.FirstOrDefault() is { } previous)
                saved[previous.Key] = old.Tagline;
            var current = list.Stories.ToDictionary(s => s.Key);
            foreach (var story in old.List.Stories)
            {
                if (current.TryGetValue(story.Key, out var candidate) && Claim(story) == Claim(candidate) &&
                    (old.Copy == null && old.History == null && old.Version != ClaimsVersion(old.List) && old.Version != VersionOf(old.List) ||
                     Evidence(story) == Evidence(candidate))) continue;
                changed = true;
                saved.Remove(story.Key);
                copy.Remove(story.Key);
                notice = "Evidence changed. Review refreshed copy. Missing stories drop out and the strongest available lead replaces a missing pick.";
            }
            if (changed && (placement != null || decision is not ("auto" or "hold")))
            {
                placement = old.Front.Select(s => s.Key).Where(current.ContainsKey).ToArray();
                if (placement.Length == 0 || !current.ContainsKey(old.Front[0].Key)) placement = null;
                if (decision != "hold") decision = placement == null ? "auto" : Letter(list, placement[0]);
            }
        }
        var next = new Edition(list, old != null && !changed ? old.Version : VersionOf(list), decision,
            Edition.DraftStatus(list, decision), null, (old?.Revision ?? 0) + (changed ? 1 : 0), placement,
            saved, copy, old?.History, notice);
        if (next.Front.FirstOrDefault() is { } first)
            next = next with { Tagline = saved.GetValueOrDefault(first.Key) };
        Save(Draft(date), next, true);
        // A lead or a confirmed quiet day runs at 7. Anything less waits for the last call, in case
        // the missing facts arrive. A hold always wins, and a published file never changes.
        var settled = list.Blocker == null && (next.Lead != null || list.Schedule == EditionSchedule.ConfirmedEmpty);
        var deadline = TimeSpan.FromMinutes(scheduled ? 541 : 540);
        var supported = !scheduled || list.Finals is { Length: > 0 } || list.OnThisDay != null ||
            list.Reason == MorningPaper.NoResults;
        if (local.Hour >= 7 && clock() < local.Date + deadline && decision != "hold" &&
            (settled || local.TimeOfDay >= LastCall && supported))
        {
            Directory.CreateDirectory(Path.Combine(root, "public"));
            Save(Published(date), Public(next, source), false);
            return next with { Status = "published" };
        }
        return next;
    }
}
