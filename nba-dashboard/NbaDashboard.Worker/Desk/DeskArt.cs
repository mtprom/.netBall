using System.Globalization;
using System.Text.Json;
using NbaDashboard.Core.Editorial;
using SkiaSharp;

namespace NbaDashboard.Worker.Desk;

// The pictures the Telegram editor sees, in the paper's own type, portraits and team colors.
// Everything printed here comes from the same projection the public page reads.
public static class DeskArt
{
    public const int Width = 1080, Height = 1350;
    private static readonly SKColor Paper = SKColor.Parse("#faf7ef"), Ink = SKColor.Parse("#201e19"),
        Muted = SKColor.Parse("#68645b"), Rule = SKColor.Parse("#d5cfc0"), Rust = SKColor.Parse("#aa391e"), Green = SKColor.Parse("#1f6b3a");
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "art");
    private static SKTypeface Face(string name) => SKTypeface.FromFile(Path.Combine(Folder, "fonts", name + ".ttf"))
        ?? throw new InvalidDataException($"Missing font {name}.");
    private static readonly Lazy<SKTypeface> Serif = new(() => Face("Newsreader-ExtraBold")), Text = new(() => Face("Newsreader-Medium")),
        Sans = new(() => Face("DMSans-Regular")), Bold = new(() => Face("DMSans-Bold"));

    private sealed record Credit(string Author, string Licence);
    private static readonly Lazy<Dictionary<string, Credit>> Credits = new(() =>
        JsonSerializer.Deserialize<Dictionary<string, Credit>>(File.ReadAllText(Path.Combine(Folder, "portraits.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? []);

    // Matches TEAM_COLORS in nba-frontend/src/data/teams.ts. A test compares the two.
    public static readonly Dictionary<int, (string Primary, string Secondary)> Teams = new()
    {
        [1610612737] = ("#E03A3E", "#C1D32F"), // Atlanta Hawks
        [1610612738] = ("#007A33", "#BA9653"), // Boston Celtics
        [1610612751] = ("#000000", "#FFFFFF"), // Brooklyn Nets
        [1610612766] = ("#1D1160", "#00788C"), // Charlotte Hornets
        [1610612741] = ("#CE1141", "#000000"), // Chicago Bulls
        [1610612739] = ("#860038", "#FDBB30"), // Cleveland Cavaliers
        [1610612765] = ("#C8102E", "#1D42BA"), // Detroit Pistons
        [1610612754] = ("#002D62", "#FDBB30"), // Indiana Pacers
        [1610612748] = ("#98002E", "#F9A01B"), // Miami Heat
        [1610612749] = ("#00471B", "#EEE1C6"), // Milwaukee Bucks
        [1610612752] = ("#006BB6", "#F58426"), // New York Knicks
        [1610612753] = ("#0077C0", "#C4CED4"), // Orlando Magic
        [1610612755] = ("#006BB6", "#ED174C"), // Philadelphia 76ers
        [1610612761] = ("#CE1141", "#000000"), // Toronto Raptors
        [1610612764] = ("#002B5C", "#E31837"), // Washington Wizards
        [1610612742] = ("#00538C", "#B8C4CA"), // Dallas Mavericks
        [1610612743] = ("#0E2240", "#FEC524"), // Denver Nuggets
        [1610612744] = ("#1D428A", "#FFC72C"), // Golden State Warriors
        [1610612745] = ("#CE1141", "#C4CED4"), // Houston Rockets
        [1610612746] = ("#C8102E", "#1D428A"), // LA Clippers
        [1610612747] = ("#552583", "#FDB927"), // Los Angeles Lakers
        [1610612763] = ("#5D76A9", "#12173F"), // Memphis Grizzlies
        [1610612750] = ("#0C2340", "#236192"), // Minnesota Timberwolves
        [1610612740] = ("#0C2340", "#C8102E"), // New Orleans Pelicans
        [1610612760] = ("#007AC1", "#EF3B24"), // Oklahoma City Thunder
        [1610612756] = ("#1D1160", "#E56020"), // Phoenix Suns
        [1610612757] = ("#E03A3E", "#000000"), // Portland Trail Blazers
        [1610612758] = ("#5A2D81", "#63727A"), // Sacramento Kings
        [1610612759] = ("#C4CED4", "#000000"), // San Antonio Spurs
        [1610612762] = ("#002B5C", "#F9A01B"), // Utah Jazz
    };

    /// <summary>One listed story as the page would print it, with its place on the front (0 is the lead, -1 is off the page).</summary>
    public sealed record Card(PublishedStory Story, int Slot, bool SeasonChecked);

    public static Card[] Cards(Edition edition)
    {
        // A held paper prints nothing, but the editor still needs to see what is being held.
        var paper = EditionStore.Public(edition with { Decision = "auto", Placement = edition.Front.Select(s => s.Key).ToArray() }, EditionSource.Nba);
        var printed = paper.Stories.Concat(paper.ReadingRoom ?? []).ToLookup(s => s.Id);
        return edition.List.Stories.Select(story => new Card(printed[EditionStore.PrintedId(edition.List, story)].First(),
            Array.FindIndex(edition.Front, s => s.Key == story.Key), story.Article?.SeasonChecked == true)).ToArray();
    }

    /// <summary>A last name short enough for a button or a tile.</summary>
    public static string Short(PublishedStory story)
    {
        if (story.PlayerName is not { Length: > 0 } name) return story.ResultText.Split(" · ") is [var a, var b]
            ? $"{a.Split(' ')[0]}–{b.Split(' ')[0]}" : story.Place;
        var parts = name.Split(' ');
        var last = parts.Length > 2 && parts[^1].TrimEnd('.') is "Jr" or "Sr" or "II" or "III" or "IV" ? parts[^2] : parts[^1];
        return last;
    }

    private static string Slot(int slot) => slot switch { 0 => "LEAD", > 0 => $"BRIEF {slot}", _ => "READING ROOM" };

    public static byte[] Front(Edition edition, Card[] cards, string? stamp) => Draw(canvas =>
    {
        Masthead(canvas, edition.List.Edition);
        var front = cards.Select((card, index) => (card, index)).Where(c => c.card.Slot >= 0).OrderBy(c => c.card.Slot).ToArray();
        var (lead, _) = front[0];
        var solo = front.Length == 1;
        Poster(canvas, lead.Story, SKRect.Create(40, 130, 1000, solo ? 760 : 490));
        var bottom = solo ? 890 : 620;
        Fit(canvas, lead.Story.Headline, Serif.Value, SKRect.Create(40, bottom + 20, 1000, solo ? 250 : 166), 66, Ink);
        for (var i = 1; i < front.Length; i++)
        {
            var left = front.Length == 2 ? 40 : i == 1 ? 40 : 550;
            var width = front.Length == 2 ? 1000 : 490;
            canvas.DrawRect(left, 822, width, 3, Fill(Ink));
            Poster(canvas, front[i].card.Story, SKRect.Create(left, 842, width, 256));
            Fit(canvas, front[i].card.Story.Headline, Serif.Value, SKRect.Create(left, 1112, width, 160), 42, Ink);
        }
        PhotoCredit(canvas, front.Select(f => f.card.Story));
        if (stamp != null) Stamp(canvas, stamp, stamp == "HELD" ? Rust : Green, 540, 375);
    });

    public static byte[] Story(Card card, int index, int count, string? tagline) => Draw(canvas =>
    {
        Poster(canvas, card.Story, SKRect.Create(0, 0, Width, 800), large: true);
        Tag(canvas, Slot(card.Slot), 40, 40, card.Slot < 0 ? Muted : Rust);
        var place = $"{index + 1} of {count}";
        Write(canvas, place, Bold.Value, 34, Width - 40 - Font(Bold.Value, 34).MeasureText(place), 80, Tone(card.Story.TeamId).Text);
        var top = 832f;
        top = Fit(canvas, card.Story.Headline, Serif.Value, SKRect.Create(40, top, 1000, tagline == null ? 330 : 236), 84, Ink);
        if (tagline != null) Fit(canvas, tagline, Text.Value, SKRect.Create(40, top + 14, 1000, 1196 - top - 14), 46, Rust);
        canvas.DrawRect(40, 1212, 1000, 3, Fill(Ink));
        Score(canvas, card.Story, 1272);
        PhotoCredit(canvas, [card.Story]);
    });

    /// <summary>The back of a story card: the intro that will print and the numbers behind it.</summary>
    public static byte[] Proof(Card card, string intro) => Draw(canvas =>
    {
        var (ground, _, text) = Tone(card.Story.TeamId);
        canvas.DrawRect(0, 0, Width, 130, Fill(ground));
        Fit(canvas, card.Story.PlayerName ?? card.Story.ResultText, Serif.Value, SKRect.Create(40, 28, 1000, 84), 66, text);
        var top = Fit(canvas, intro, Text.Value, SKRect.Create(40, 160, 1000, 430), 50, Ink) + 40;
        canvas.DrawRect(40, top, 1000, 3, Fill(Ink));
        var area = new SKRect(40, top + 30, 1040, 1180);
        if (card.Story.Art is { Scores.Length: > 3 } art) Strip(canvas, art, ground, area);
        else if (card.Story.Evidence is { } evidence) Table(canvas, evidence, area);
        Write(canvas, card.SeasonChecked ? "✓" : "!", Bold.Value, 40, 40, 1262, card.SeasonChecked ? Green : Rust, check: true);
        Write(canvas, card.SeasonChecked ? "Checked against the season log" : "Checked against the box score only", Bold.Value, 34, 96, 1260, card.SeasonChecked ? Green : Rust);
    });

    public static byte[] All(Card[] cards) => Draw(canvas =>
    {
        const int gap = 16, left = 40;
        var rows = (cards.Length + 1) / 2;
        var height = Math.Min(400f, (1270f - gap * (rows - 1)) / rows);
        // Short lists sit in the middle of the picture.
        var start = (Height - rows * height - gap * (rows - 1)) / 2 - 10;
        for (var i = 0; i < cards.Length; i++)
        {
            var box = SKRect.Create(left + i % 2 * (492 + gap), start + i / 2 * (height + gap), 492, height);
            Poster(canvas, cards[i].Story, box, name: true);
            Badge(canvas, $"{i + 1}", box.Left + 12, box.Top + 12);
            if (cards[i].Slot >= 0) Tag(canvas, Slot(cards[i].Slot), box.Left + 84, box.Top + 16, Rust, 24);
        }
        PhotoCredit(canvas, cards.Select(c => c.Story), 13);
    });

    public static byte[] Empty(Edition edition, string title, string? stamp) => Draw(canvas =>
    {
        Masthead(canvas, edition.List.Edition);
        var top = Fit(canvas, title, Serif.Value, SKRect.Create(40, 170, 1000, 420), 100, Ink) + 50;
        foreach (var line in (edition.List.Finals ?? []).Take(15))
        {
            canvas.DrawRect(40, top, 1000, 2, Fill(Rule));
            Write(canvas, line, Bold.Value, 32, 40, top + 36, Ink);
            top += 46;
        }
        if (stamp != null) Stamp(canvas, stamp, stamp == "HELD" ? Rust : Green, 540, 1180);
    });

    private static byte[] Draw(Action<SKCanvas> paint)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Cannot draw.");
        surface.Canvas.Clear(Paper);
        paint(surface.Canvas);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    private static SKPaint Fill(SKColor color) => new() { Color = color, IsAntialias = true };
    private static SKFont Font(SKTypeface face, float size) => new(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true };

    private static void Write(SKCanvas canvas, string text, SKTypeface face, float size, float x, float y, SKColor color, bool check = false)
    {
        using var paint = Fill(color);
        if (check && text == "✓")
        {
            // Neither face has a check mark.
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 7;
            canvas.DrawLine(x + 2, y - 16, x + 15, y - 3, paint);
            canvas.DrawLine(x + 13, y - 3, x + 40, y - 34, paint);
            return;
        }
        using var font = Font(face, size);
        canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
    }

    // Wraps to the widest size that fits the box, and returns where the text ends.
    private static float Fit(SKCanvas canvas, string text, SKTypeface face, SKRect box, float size, SKColor color)
    {
        const float leading = 1.1f;
        for (; ; size -= 2)
        {
            using var font = Font(face, size);
            var lines = Wrap(text, font, box.Width);
            var last = size <= 20;
            if (!last && (lines.Count * size * leading > box.Height || lines.Any(l => font.MeasureText(l) > box.Width))) continue;
            var y = box.Top + size * 0.86f;
            foreach (var line in lines)
            {
                if (y > box.Bottom + size) break;
                Write(canvas, line, face, size, box.Left, y, color);
                y += size * leading;
            }
            return Math.Min(box.Bottom, box.Top + lines.Count * size * leading);
        }
    }

    private static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && font.MeasureText(next) > width) { lines.Add(line); line = word; }
            else line = next;
        }
        lines.Add(line);
        return lines;
    }

    private static void Masthead(SKCanvas canvas, DateOnly date)
    {
        Write(canvas, ".netBall", Serif.Value, 66, 40, 84, Ink);
        var day = date.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);
        Write(canvas, day, Bold.Value, 32, 1040 - Font(Bold.Value, 32).MeasureText(day), 80, Muted);
        canvas.DrawRect(40, 108, 1000, 4, Fill(Ink));
    }

    private static void Badge(SKCanvas canvas, string text, float x, float y)
    {
        canvas.DrawCircle(x + 30, y + 30, 32, Fill(Ink));
        canvas.DrawCircle(x + 30, y + 30, 29, Fill(Paper));
        using var font = Font(Bold.Value, text.Length > 1 ? 32 : 38);
        Write(canvas, text, Bold.Value, font.Size, x + 30 - font.MeasureText(text) / 2, y + 30 + font.Size * 0.35f, Ink);
    }

    private static void Tag(SKCanvas canvas, string text, float x, float y, SKColor color, float size = 34)
    {
        using var font = Font(Bold.Value, size);
        canvas.DrawRect(x, y, font.MeasureText(text) + size, size * 1.6f, Fill(color));
        Write(canvas, text, Bold.Value, size, x + size / 2, y + size * 1.15f, Paper);
    }

    private static void Stamp(SKCanvas canvas, string text, SKColor color, float x, float y)
    {
        canvas.Save();
        canvas.RotateDegrees(-9, x, y);
        using var font = Font(Serif.Value, 130);
        var width = font.MeasureText(text);
        var box = SKRect.Create(x - width / 2 - 36, y - 92, width + 72, 184);
        canvas.DrawRect(box, Fill(Paper));
        using var line = new SKPaint { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = 12, IsAntialias = true };
        canvas.DrawRect(box, line);
        Write(canvas, text, Serif.Value, 130, x - width / 2, y + 42, color);
        canvas.Restore();
    }

    private static double Luminance(SKColor c)
    {
        static double Linear(byte v) { var n = v / 255d; return n <= 0.03928 ? n / 12.92 : Math.Pow((n + 0.055) / 1.055, 2.4); }
        return 0.2126 * Linear(c.Red) + 0.7152 * Linear(c.Green) + 0.0722 * Linear(c.Blue);
    }

    private static double Contrast(SKColor a, SKColor b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static (SKColor Ground, SKColor Detail, SKColor Text) Tone(int? team)
    {
        if (team is not { } id || !Teams.TryGetValue(id, out var colors)) return (Ink, Rust, Paper);
        var (ground, detail) = (SKColor.Parse(colors.Primary), SKColor.Parse(colors.Secondary));
        var text = Contrast(ground, Paper) >= 4.5 ? Paper : Ink;
        return (ground, Contrast(ground, detail) >= 1.8 ? detail : text, text);
    }

    private static SKBitmap? Portrait(int? player)
    {
        if (player is not { } id || !Credits.Value.ContainsKey(id.ToString(CultureInfo.InvariantCulture))) return null;
        var path = Path.Combine(Folder, "portraits", $"{id}.webp");
        return File.Exists(path) ? SKBitmap.Decode(path) : null;
    }

    private static void Poster(SKCanvas canvas, PublishedStory story, SKRect box, bool large = false, bool name = false)
    {
        var (ground, detail, text) = Tone(story.TeamId);
        canvas.Save();
        canvas.ClipRect(box);
        canvas.DrawRect(box, Fill(ground));
        // A game with no single number is told by its score.
        var value = story.Figure?.Value ?? "";
        var label = story.Figure?.Label ?? "";
        using var portrait = story.Figure == null ? null : Portrait(story.PlayerId);
        var dots = portrait == null && label == "Points" && int.TryParse(value, out var points) && points is > 0 and <= 100 ? points : 0;
        var beside = portrait != null || dots > 0;
        if (portrait != null)
        {
            var size = Math.Min(box.Height * (large ? 0.97f : 1.06f), box.Width * 0.69f);
            var x = Math.Max(box.Left + box.Width * 0.49f, box.Right - size * 0.9f);
            using var image = SKImage.FromBitmap(portrait);
            canvas.DrawImage(image, SKRect.Create(x, box.Bottom - size + (large ? 0 : size * 0.05f), size, size),
                new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        else if (dots > 0)
        {
            var rows = (int)Math.Ceiling(dots / 10f);
            var step = Math.Min(box.Width * 0.41f / 10, box.Height * 0.8f / rows);
            var bottom = box.Bottom - box.Height * 0.12f;
            for (var i = 0; i < dots; i++)
                canvas.DrawCircle(box.Left + box.Width * 0.54f + (i % 10 + 0.5f) * step, bottom - (i / 10 + 0.5f) * step, step * 0.37f, Fill(detail));
        }
        var side = large ? 50 : 22;
        var foot = large ? 130f : name ? 54f : 24f;
        if (value.Length == 0)
        {
            // A team and its score stay on one line.
            Fit(canvas, string.Join(" ", story.ResultText.Split(" · ").Select(side => side.Replace(' ', '\u00a0'))), Serif.Value,
                SKRect.Create(box.Left + side, box.Top + box.Height * 0.38f, box.Width - side * 2, box.Height * 0.5f), large ? 170 : 90, text);
        }
        else
        {
            using var unit = Font(Serif.Value, 100);
            var room = beside ? box.Width * 0.47f - side : box.Width - side * 2;
            var size = Math.Min(room / unit.MeasureText(value) * 100, (box.Height - foot - (large ? 150 : name ? 70 : 76)) / 0.7f);
            if (name) size = Math.Min(size, box.Height * 0.68f);
            // Some figures dip below the line.
            var y = box.Bottom - foot - (large ? size * 0.04f : 0);
            var offset = Math.Max(3, size * 0.025f);
            Write(canvas, value, Serif.Value, size, box.Left + side + offset, y + offset, Ink);
            if (Contrast(ground, Paper) < 3)
            {
                using var font = Font(Serif.Value, size);
                using var edge = new SKPaint { Color = Ink, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(3, size * 0.02f), IsAntialias = true };
                canvas.DrawText(value, box.Left + side, y, SKTextAlign.Left, font, edge);
            }
            Write(canvas, value, Serif.Value, size, box.Left + side, y, Paper);
            if (large)
            {
                Fit(canvas, label.ToUpperInvariant(), Bold.Value, SKRect.Create(box.Left + side, box.Bottom - foot + 23, box.Width * (beside ? 0.47f : 0.9f) - side, 40), 34, text);
                if (story.PlayerName is { } player)
                    Fit(canvas, player, Bold.Value, SKRect.Create(box.Left + side, box.Bottom - foot + 68, box.Width * (beside ? 0.47f : 0.9f) - side, 44), 34, text);
            }
        }
        if (name && value.Length > 0) Fit(canvas, Short(story), Bold.Value, SKRect.Create(box.Left + side, box.Bottom - 44, box.Width * 0.5f - side, 36), 30, text);
        canvas.Restore();
    }

    private static void Score(SKCanvas canvas, PublishedStory story, float y)
    {
        if (story.Game is not { } game || story.ResultText.Split(" · ") is not [var away, var home])
        {
            Fit(canvas, story.ResultText, Bold.Value, SKRect.Create(40, y - 42, 1000, 50), 42, Ink);
            return;
        }
        var won = game.HomeScore > game.VisitorScore;
        var x = 40f;
        foreach (var (line, winner, team) in new[] { (away, !won, game.VisitorTeamId), (home, won, game.HomeTeamId) })
        {
            canvas.DrawRect(x, y - 34, 14, 38, Fill(Tone(team).Ground));
            var face = winner ? Bold.Value : Sans.Value;
            Write(canvas, line, face, 46, x + 28, y, winner ? Ink : Muted);
            x += Font(face, 46).MeasureText(line) + 80;
        }
    }

    private static void Strip(SKCanvas canvas, StoryArt art, SKColor color, SKRect area)
    {
        var recent = art.Graphic == "run" ? 3 : 1;
        // Later games matter most, and thin bars stop being readable.
        var scores = art.Scores.TakeLast(24).ToArray();
        var max = Math.Max(1, scores.Max());
        var earlier = art.Scores[..^recent];
        var step = area.Width / scores.Length;
        var size = Math.Min(38, step * 0.72f);
        var bottom = area.Bottom - 76;
        var room = bottom - area.Top - 60;
        for (var i = 0; i < scores.Length; i++)
        {
            var featured = i >= scores.Length - recent;
            var height = Math.Max(3, room * scores[i] / max);
            canvas.DrawRect(area.Left + i * step + step * 0.1f, bottom - height, step * 0.8f, height, Fill(featured ? color : SKColor.Parse("#b5b0a2")));
            using var font = Font(Bold.Value, featured ? size * 1.25f : size);
            var label = scores[i].ToString(CultureInfo.InvariantCulture);
            var x = Math.Min(area.Left + (i + 0.5f) * step - font.MeasureText(label) / 2, area.Right - font.MeasureText(label));
            Write(canvas, label, Bold.Value, font.Size, x, bottom - height - 12, featured ? Ink : Muted);
        }
        canvas.DrawRect(area.Left, bottom, area.Width, 3, Fill(Ink));
        var average = earlier.Average().ToString("0.0", CultureInfo.InvariantCulture);
        Write(canvas, FormattableString.Invariant($"Averaged {average} in the {earlier.Length} games before"), Sans.Value, 34, area.Left, area.Bottom - 20, Muted);
    }

    private static void Table(SKCanvas canvas, StoryEvidence evidence, SKRect area)
    {
        var top = Fit(canvas, evidence.Title, Bold.Value, SKRect.Create(area.Left, area.Top, area.Width, 84), 36, Ink) + 16;
        var count = evidence.Columns.Length;
        string Cell(object value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (evidence.Rows is [var only] && count > 4)
        {
            // One player's line reads better as big numbers than as a one-row table.
            var wide = area.Width / 4;
            for (var i = 1; i < count; i++)
            {
                var (x, y) = (area.Left + (i - 1) % 4 * wide, top + 30 + (i - 1) / 4 * 190);
                Fit(canvas, Cell(only[i]), Serif.Value, SKRect.Create(x, y, wide - 20, 100), 88, Ink);
                Write(canvas, evidence.Columns[i], Bold.Value, 30, x, y + 130, Muted);
            }
            return;
        }
        var first = count > 6 ? area.Width * 0.27f : count > 3 ? area.Width / count : area.Width * 0.6f;
        void Row(Func<int, string> text, Func<int, SKTypeface> face, SKColor color)
        {
            for (var i = 0; i < count; i++)
            {
                var x = area.Left + (i == 0 ? 0 : first + (i - 1) * (area.Width - first) / (count - 1));
                var width = (i == 0 ? first : (area.Width - first) / (count - 1)) - 12;
                Fit(canvas, text(i), face(i), SKRect.Create(x, top + 8, width, 42), count > 6 ? 30 : 34, color);
            }
            canvas.DrawRect(area.Left, top + 52, area.Width, 2, Fill(Rule));
            top += 54;
        }
        Row(i => evidence.Columns[i], _ => Bold.Value, Muted);
        foreach (var row in evidence.Rows.Take(Math.Max(1, (int)((area.Bottom - top) / 54))))
            Row(i => Cell(row[i]), i => i == evidence.Strong ? Bold.Value : Sans.Value, Ink);
    }

    // The licenses ask for the photographer's name wherever a portrait is shown.
    private static void PhotoCredit(SKCanvas canvas, IEnumerable<PublishedStory> stories, float size = 20)
    {
        var names = stories.Where(s => s.Figure != null && s.PlayerId != null).Select(s => s.PlayerId!.Value.ToString(CultureInfo.InvariantCulture)).Distinct()
            .Where(id => File.Exists(Path.Combine(Folder, "portraits", id + ".webp")))
            .Select(id => Credits.Value.GetValueOrDefault(id)).OfType<Credit>().Select(c => $"{c.Author}, {c.Licence}").Distinct().ToArray();
        if (names.Length > 0)
            Fit(canvas, $"Photos: {string.Join(" · ", names)}", Sans.Value, SKRect.Create(40, 1302, 1000, 40), size, Muted);
    }
}
