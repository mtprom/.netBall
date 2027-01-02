using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Worker.Desk;

public record Edition(Shortlist List, string Version, string Decision, string Status,
    string? Tagline = null, long Revision = 0, string[]? Placement = null,
    Dictionary<string, string>? SavedTaglines = null)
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

    // Everything a reader may see. The lead comes first and the other picks keep their order.
    public static PublishedEdition Public(Edition edition, string source, bool reconstructed = false)
    {
        var list = edition.List;
        var stories = edition.Decision == "hold" ? [] : edition.Front;
        string Id(Story s) => FormattableString.Invariant($"{list.Edition:yyyy-MM-dd}-{s.GameId}-{s.Angle}-{s.PlayerId ?? s.TeamId}");
        PublishedStory Print(Story story, int place)
        {
            var article = story.Article;
            // An editor's tagline takes the summary's place, and the summary opens the article.
            var tagline = place == 0 ? edition.Tagline : null;
            string[] summary = article == null ? [] : [article.Summary];
            var graphic = story.Angle switch { "career-high" or "season-high" => "breakout", "slump" => "drop", "streak" => "run", _ => null };
            return new(Id(story), article?.Place ?? "", story.Headline, tagline ?? article?.Summary ?? "",
                [.. tagline == null ? [] : summary, .. article?.Body ?? []], article?.Game, story.Result, story.GameId,
                story.TeamId, story.PlayerId, story.Player,
                story.Points is { } points ? new(points.ToString(CultureInfo.InvariantCulture), "Points")
                    : story.Angle == "finish" ? new("1", "Point margin") : null,
                story is { Points: { } own, Teammates: { } rest } ? [new(story.Player ?? "Featured player", own), new("Teammates", rest)] : null,
                graphic != null && story.Scores is { } scores ? new(graphic, scores) : null, article?.Evidence,
                // A game from an earlier year has nothing to do with last night, even with the same team.
                ReferenceEquals(story, list.OnThisDay) ? [] : stories.Where(s => !ReferenceEquals(s, story) && (s.GameId == story.GameId || (s.TeamId != null && s.TeamId == story.TeamId))).Select(Id).ToArray(),
                source == EditionSource.Fictional ? ["Fictional sample data."] : article == null ? []
                    : [article.SeasonChecked || reconstructed ? "NBA box scores, checked against the NBA’s season player log."
                        : "NBA box score, checked against the final score.",
                        .. story.LastTime == null ? Array.Empty<string>() : ["Last time: every regular-season game in between, checked against the NBA’s season player logs."]],
                story.LastTime);
        }
        // A team whose story is already in the paper has no second copy here.
        var printed = stories.Select(Id).ToHashSet();
        var limited = list.Reason != null || list.Schedule == EditionSchedule.Unconfirmed;
        return new(PublishedEdition.Schema, source, list.Edition, list.Edition.AddDays(-1), edition.Version,
            limited ? "limited" : "complete", list.Schedule, list.Reason, reconstructed, list.Note,
            stories.Select(Print).ToArray(), list.Finals ?? [], list.OnThisDay is { } past ? Print(past, 1) : null,
            list.Teams?.Where(s => !printed.Contains(Id(s))).Select(s => Print(s, 1)).ToArray());
    }

    // Names what an editor chose from. It covers the claims and not the file's layout, so adding a
    // field to a story cannot look like new evidence.
    public static string VersionOf(Shortlist list) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            list.Edition, list.Blocker, list.Schedule,
            stories = list.Stories.Select(Claim)
        }, Json)))[..16];

    private sealed record Claimed(string GameId, string Angle, int? PlayerId, int? Points, int? Teammates, string Headline, string Result);
    private static Claimed Claim(Story s) => new(s.GameId, s.Angle, s.PlayerId, s.Points, s.Teammates, s.Headline, s.Result);

    // Compares the lists themselves. A draft saved by an earlier release has an older kind of version.
    private static bool Same(Edition draft, Shortlist list) => VersionOf(draft.List) == VersionOf(list);

    // Season stories can arrive after an editor has chosen from the plain list. That is not new
    // evidence against the choice, so keep the list the editor saw instead of holding the paper.
    public static Shortlist KeepChoice(Edition? draft, Shortlist ranked, Shortlist plain) =>
        draft is { Decision: not "auto" } && Same(draft, plain) && !Same(draft, ranked) ? plain : ranked;

    private FileStream Lock()
    {
        Directory.CreateDirectory(root);
        return File.Open(Path.Combine(root, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static void Save(string path, object value, bool replace)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json));
        File.Move(tmp, path, replace);
    }

    public Edition? Read(DateOnly date)
    {
        if (!File.Exists(Draft(date))) return null;
        var draft = JsonSerializer.Deserialize<Edition>(File.ReadAllText(Draft(date)), Json)!;
        return File.Exists(Published(date)) ? draft with { Status = "published" } : draft;
    }

    public Edition Choose(DateTime local, string version, string action, long? revision = null) =>
        Edit(local, version, revision, draft =>
        {
            if (action is not ("hold" or "reset") &&
                (action.Length != 1 || action[0] < 'A' || action[0] >= 'A' + draft.List.Stories.Length))
                throw new InvalidOperationException("Use a listed letter, hold or reset.");
            if (action == "hold") return draft with { Decision = "hold", Status = "held" };
            if (action == "reset")
                return draft with { Decision = "auto", Status = Edition.DraftStatus(draft.List, "auto"),
                    Placement = null, Tagline = null, SavedTaglines = null };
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
        Edit(local, version, revision, draft =>
        {
            if (draft.Lead == null) throw new InvalidOperationException("Select a story first.");
            if (text != null && (text.Trim().Length is 0 or > 120 || text.Any(char.IsControl) ||
                text.Contains('\u2028') || text.Contains('\u2029')))
                throw new InvalidOperationException("Use one line of 1–120 characters.");
            var saved = new Dictionary<string, string>(draft.SavedTaglines ?? []);
            if (text == null) saved.Remove(draft.Lead.Key);
            else saved[draft.Lead.Key] = text.Trim();
            return draft with { Tagline = text?.Trim(), SavedTaglines = saved };
        });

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

    public Edition Tick(DateTime local, Shortlist list)
    {
        using var guard = Lock();
        var date = DateOnly.FromDateTime(local);
        if (date != list.Edition) throw new InvalidOperationException("Wrong edition date.");
        var old = Read(date);
        if (old?.Status == "published") return old;
        var changed = old != null && !Same(old, list);
        // A changed shortlist can never silently redirect an editor's selection.
        var decision = old == null || !changed || old.Decision == "auto" ? old?.Decision ?? "auto" : "hold";
        var placement = changed ? null : old?.Placement;
        var next = new Edition(list, old != null && !changed ? old.Version : VersionOf(list), decision,
            Edition.DraftStatus(list, decision), null, (old?.Revision ?? 0) + (changed ? 1 : 0), placement);
        // A tagline belongs to one lead and lasts while that lead's claim does, even if the briefs change.
        if (!changed && old != null)
            next = next with { Tagline = old.Tagline, SavedTaglines = old.SavedTaglines };
        else if (old?.Lead is { } was && next.Lead is { } lead && Claim(was) == Claim(lead)) next = next with { Tagline = old.Tagline };
        Save(Draft(date), next, true);
        // A lead or a confirmed quiet day runs at 7. Anything less waits for the last call, in case
        // the missing facts arrive. A hold always wins, and a published file never changes.
        var settled = list.Blocker == null && (next.Lead != null || list.Schedule == EditionSchedule.ConfirmedEmpty);
        if (local.Hour is >= 7 and < 9 && decision != "hold" && (settled || local.TimeOfDay >= LastCall))
        {
            Directory.CreateDirectory(Path.Combine(root, "public"));
            Save(Published(date), Public(next, source), false);
            return next with { Status = "published" };
        }
        return next;
    }
}
