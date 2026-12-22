namespace NbaDashboard.Core.Editorial;

public sealed record PhotoSubject(string GameId, int PlayerId, int TeamId, int OpponentId, string UniformEra)
{
    public bool Valid => !string.IsNullOrWhiteSpace(GameId) && PlayerId > 0 && TeamId > 0 &&
        OpponentId > 0 && OpponentId != TeamId && !string.IsNullOrWhiteSpace(UniformEra);
}

public sealed record PhotoRights(string Creator, string Source, string Credit, DateTimeOffset Starts,
    DateTimeOffset Expires, bool DailyUse, bool CommercialUse, bool MarksCleared)
{
    public bool Allows(DateTimeOffset at) => DailyUse && CommercialUse && MarksCleared &&
        Starts != default && Starts <= at && at < Expires && !string.IsNullOrWhiteSpace(Creator) &&
        !string.IsNullOrWhiteSpace(Source) && !string.IsNullOrWhiteSpace(Credit);
}

// Approved applies to this exact rendition. Never infer permission to recrop.
public sealed record PhotoCrop(string Id, int Width, int Height, decimal FocalX, decimal FocalY, bool Approved)
{
    public bool Fits(int width, int height) => Approved && !string.IsNullOrWhiteSpace(Id) &&
        FocalX is >= 0 and <= 1 && FocalY is >= 0 and <= 1 &&
        width > 0 && height > 0 && Width >= width && Height >= height &&
        (long)Width * height == (long)Height * width;
}

public sealed record StoryPhoto(string Id, string Version, PhotoSubject Subject, DateTimeOffset Captured,
    PhotoRights Rights, PhotoCrop Crop, string Caption, string Alt, bool IdentityVerified, bool Available)
{
    // Conflicting catalog entries cannot prove clearance, even if one row passes.
    internal static IEnumerable<StoryPhoto> Unambiguous(IEnumerable<StoryPhoto> catalog) =>
        catalog.Distinct().GroupBy(p => (p.Id, p.Version, p.Crop?.Id))
            .Where(group => group.Count() == 1).Select(group => group.Single());

    public bool Eligible(VisualBrief brief, DateTimeOffset at) =>
        Available && IdentityVerified && Captured != default && Captured <= at &&
        !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Version) &&
        !string.IsNullOrWhiteSpace(Caption) && !string.IsNullOrWhiteSpace(Alt) &&
        Subject is { Valid: true } && brief.Subject is { Valid: true } &&
        Subject.PlayerId == brief.Subject.PlayerId && Subject.TeamId == brief.Subject.TeamId &&
        Subject.UniformEra == brief.Subject.UniformEra &&
        (Subject.GameId != brief.Subject.GameId || Subject.OpponentId == brief.Subject.OpponentId) &&
        Rights?.Allows(at) == true && Crop?.Fits(brief.Width, brief.Height) == true;
}

public sealed record VisualBrief(PhotoSubject Subject, DateOnly Edition, string Graphic,
    int Width, int Height, bool Lead, bool PreferPhoto)
{
    // Pass prior editions only. Frame IDs survive new versions and crops.
    public IssueArt Select(IEnumerable<StoryPhoto> catalog, DateTimeOffset cutoff,
        IReadOnlyDictionary<string, DateOnly>? lastLeads = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Graphic);
        if (!PreferPhoto) return new(this, null);

        var selected = StoryPhoto.Unambiguous(catalog).Where(p => p.Eligible(this, cutoff))
            .Where(p => !Lead || lastLeads is null || !lastLeads.TryGetValue(p.Id, out var last) ||
                Edition.DayNumber - last.DayNumber >= 30)
            .OrderByDescending(p => p.Subject.GameId == Subject.GameId)
            .ThenByDescending(p => p.Subject.OpponentId == Subject.OpponentId)
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .ThenBy(p => p.Version, StringComparer.Ordinal)
            .ThenBy(p => p.Crop.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        return new(this, selected);
    }
}

public sealed record IssueArt(VisualBrief Brief, StoryPhoto? Selected)
{
    // Only the unchanged catalog rendition can serve the saved issue.
    public StoryVisual Deliver(IEnumerable<StoryPhoto> current, DateTimeOffset at)
    {
        if (Selected is not { } photo || !photo.Eligible(Brief, at) ||
            !StoryPhoto.Unambiguous(current).Contains(photo))
            return new(Brief.Graphic, null);

        var caption = photo.Subject.GameId == Brief.Subject.GameId
            ? photo.Caption : $"File photo — {photo.Caption}";
        return new(Brief.Graphic, new PhotoDisplay(photo.Id, photo.Version, photo.Crop,
            caption, photo.Rights.Credit, photo.Alt));
    }
}

public sealed record PhotoDisplay(string Id, string Version, PhotoCrop Crop, string Caption,
    string Credit, string Alt);
public sealed record StoryVisual(string Graphic, PhotoDisplay? Photo);
