namespace NbaDashboard.Core.Editorial;

// Chooses the order of the shortlist. The first three are the front page.
public static class FrontPage
{
    private const int Listed = 10;
    private const int Front = 3;

    // How much weaker a different kind of story may be and still go ahead of a third helping of the same.
    private const decimal Reach = 20m;

    // Angles that read alike next to each other. Anything not listed is its own kind.
    private static readonly Dictionary<string, string> Families = new()
    {
        ["career-high"] = "scoring", ["season-high"] = "scoring", ["scoring"] = "scoring", ["share"] = "scoring", ["duel"] = "scoring",
        ["streak"] = "run", ["long-run"] = "run",
        ["triple-double"] = "all-around", ["one-short"] = "all-around", ["unmatched"] = "all-around", ["glass"] = "all-around", ["passing"] = "all-around",
        ["threes"] = "shooting", ["perfect"] = "shooting",
        ["bench"] = "role", ["quick"] = "role", ["quiet-star"] = "role",
        ["old-team"] = "comeback", ["return"] = "comeback",
        ["team-run"] = "team run", ["team-skid"] = "team run", ["snapped"] = "team run", ["jinx"] = "team run",
        ["upset"] = "result", ["reversal"] = "result", ["fewer-baskets"] = "result", ["finish"] = "result",
    };

    private static string Family(Story story) => Families.GetValueOrDefault(story.Angle, story.Angle);

    // Strongest first, except that a third story of one kind gives way to the strongest of another kind,
    // if one is close enough.
    public static Story[] Arrange(IReadOnlyList<NightStory> ranked)
    {
        var left = ranked.ToList();
        var front = new List<NightStory>();
        while (left.Count > 0 && front.Count < Front)
        {
            bool Third(NightStory s) => front.Count(f => Family(f.Story) == Family(s.Story)) >= 2;
            var next = left.FirstOrDefault(s => !Third(s) && s.Score >= left[0].Score - Reach) ?? left[0];
            front.Add(next);
            left.Remove(next);
        }
        return [.. front.Concat(left).Take(Listed).Select(s => s.Story)];
    }
}
