using System.Security.Cryptography;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Worker.Desk;

public record Edition(Shortlist List, string Version, string Decision, string Status,
    string? Tagline = null, long Revision = 0)
{
    public static string DraftStatus(Shortlist list, string decision) =>
        decision == "hold" ? "held" : list.Blocker == null ? "ready" : "waiting";

    public Story? Lead => Decision == "hold" || List.Stories.Length == 0 ? null :
        List.Stories[Decision == "auto" ? 0 : Decision[0] - 'A'];
}

// One Linux host. Only the public subdirectory is mounted into the frontend.
public class EditionStore(string root)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private string Draft(DateOnly date) => Path.Combine(root, $"{date:yyyy-MM-dd}.json");
    private string Published(DateOnly date) => Path.Combine(root, "public", $"{date:yyyy-MM-dd}.json");

    // Everything a reader may see. The other listed stories run as briefs, in their order.
    public static object Public(Edition edition, Story lead, bool reconstructed = false) => new
    {
        edition = edition.List.Edition, gameDate = edition.List.Edition.AddDays(-1), edition.Version,
        reconstructed, lead, briefs = edition.List.Stories.Where(s => s != lead), edition.Tagline
    };

    public static string VersionOf(Shortlist list) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(list, Json)))[..16];

    // Season stories can arrive after an editor has chosen from the plain list. That is not new
    // evidence against the choice, so keep the list the editor saw instead of holding the paper.
    public static Shortlist KeepChoice(Edition? draft, Shortlist ranked, Shortlist plain) =>
        draft is { Decision: not "auto" } && VersionOf(plain) == draft.Version ? plain : ranked;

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
            var decision = action == "reset" ? "auto" : action;
            var next = draft with { Decision = decision, Status = Edition.DraftStatus(draft.List, decision) };
            return next with { Tagline = next.Lead == draft.Lead && action != "reset" ? draft.Tagline : null };
        });

    public Edition SetTagline(DateTime local, string version, long revision, string? text) =>
        Edit(local, version, revision, draft =>
        {
            if (draft.Lead == null) throw new InvalidOperationException("Select a story first.");
            if (text != null && (text.Trim().Length is 0 or > 120 || text.Any(char.IsControl) ||
                text.Contains('\u2028') || text.Contains('\u2029')))
                throw new InvalidOperationException("Use one line of 1–120 characters.");
            return draft with { Tagline = text?.Trim() };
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
        var version = VersionOf(list);
        // A changed shortlist can never silently redirect an editor's selection.
        var decision = old == null || old.Version == version || old.Decision == "auto"
            ? old?.Decision ?? "auto" : "hold";
        var changed = old != null && old.Version != version;
        var next = new Edition(list, version, decision, Edition.DraftStatus(list, decision),
            changed ? null : old?.Tagline, (old?.Revision ?? 0) + (changed ? 1 : 0));
        Save(Draft(date), next, true);
        if (local.Hour is >= 7 and < 9 && next.Lead is { } lead && list.Blocker == null)
        {
            Directory.CreateDirectory(Path.Combine(root, "public"));
            Save(Published(date), Public(next, lead), false);
            return next with { Status = "published" };
        }
        return next;
    }
}
