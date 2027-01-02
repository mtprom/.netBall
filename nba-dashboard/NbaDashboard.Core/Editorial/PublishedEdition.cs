namespace NbaDashboard.Core.Editorial;

// The one public edition file. Field names and shapes match the page's Paper and Story types in
// nba-frontend/src/types/daily.ts. See ops/EDITION-FORMAT.md before changing them.
public sealed record PublishedEdition(int SchemaVersion, string Source, DateOnly Edition, DateOnly GameDate,
    string Version, string Status, string Schedule, string? Reason, bool Reconstructed, string? Note,
    PublishedStory[] Stories, string[] Finals, PublishedStory? OnThisDay,
    PublishedStory[]? TeamStories, PublishedStory[] ReadingRoom)
{
    public const int Schema = 2;
}

// Every edition says where its facts came from. The public page refuses anything but Nba.
public static class EditionSource
{
    public const string Nba = "nba";
    public const string Fictional = "fictional";
}

public static class EditionSchedule
{
    public const string Played = "played";
    public const string ConfirmedEmpty = "confirmedEmpty";
    public const string Unconfirmed = "unconfirmed";
}

public sealed record PublishedStory(string Id, string Place, string Headline, string Deck, string[] Body,
    GameResult? Game, string ResultText, string GameId, int? TeamId, int? PlayerId, string? PlayerName,
    StoryFigure? Figure, StorySplit[]? Split, StoryArt? Art, StoryEvidence? Evidence, string[] Related, string[] Sources,
    string? LastTime = null);

public sealed record GameResult(string Id, DateOnly GameDate, string Status, int HomeTeamId, int VisitorTeamId,
    int HomeScore, int VisitorScore, int Overtimes);
public sealed record StoryFigure(string Value, string Label);
public sealed record StorySplit(string Label, int Value);
public sealed record StoryArt(string Graphic, int[] Scores);
// Cells are text or whole numbers. Strong is the column to emphasize, counted from zero.
public sealed record StoryEvidence(string Title, string Sample, string[] Columns, object[][] Rows, int? Strong);
