using System.Text.Json.Nodes;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

public class EditionRecoveryTests : IDisposable
{
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory();
    private static readonly DateTime Early = new(2026, 12, 12, 6, 58, 0);
    private static readonly DateOnly Date = DateOnly.FromDateTime(Early);
    private EditionStore Store => new(dir.FullName, EditionSource.Nba);
    private string FileName => Path.Combine(dir.FullName, "public", "2026-12-12.json");
    public void Dispose() => dir.Delete(true);

    [Theory]
    [InlineData("stories")]
    [InlineData("finals")]
    [InlineData("version")]
    [InlineData("schedule")]
    [InlineData("headline")]
    [InlineData("split")]
    [InlineData("evidence")]
    [InlineData("readingRoom")]
    [InlineData("truncated")]
    public void CorruptReleaseStopsEveryRetry(string field)
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        var list = MorningPaper.Select(Date, scores, games);
        var tick = Early.AddHours(1);
        var draft = Store.Tick(Early, list);
        Store.Move(Early, draft.Version, draft.Revision, list.Stories[^1].Key, EditionStore.StorySlot.OffPage);
        Store.Tick(tick, list);
        var issue = JsonNode.Parse(File.ReadAllText(FileName))!;
        if (field == "headline") issue["stories"]![0]![field] = null;
        else if (field == "split") issue["stories"]![0]![field] = JsonNode.Parse("[null]");
        else if (field == "evidence") issue["stories"]![0]![field] = new JsonObject();
        else if (field == "stories") issue[field] = null;
        else if (field == "readingRoom") issue[field]![0]!["headline"] = "";
        else issue.AsObject().Remove(field);
        var damaged = field == "truncated" ? "{" : issue.ToJsonString();
        File.WriteAllText(FileName, damaged);
        Assert.Contains("2026-12-12", Assert.Throws<InvalidDataException>(() => Store.Release(Date)).Message);
        Assert.Throws<InvalidDataException>(() => Store.Read(Date));
        Assert.Throws<InvalidDataException>(() => Store.Tick(tick, list));
        Assert.Equal(damaged, File.ReadAllText(FileName));
    }

    [Fact]
    public void EditionsFromBeforeTheReadingRoomPicksStillRead()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        Store.Tick(Early.AddHours(1), MorningPaper.Select(Date, scores, games));
        var issue = JsonNode.Parse(File.ReadAllText(FileName))!.AsObject();
        Assert.True(issue.Remove("readingRoom"));
        File.WriteAllText(FileName, issue.ToJsonString());
        Assert.Equal("complete", Store.Release(Date)?.Status);
        Assert.Equal("published", Store.Read(Date)?.Status);
    }

    [Fact]
    public void RestartAfterInterruptedWritesKeepsCommittedFiles()
    {
        var list = Shortlist.Quiet(Date);
        var draft = Store.Tick(Early, list);
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        File.WriteAllText(FileName + ".tmp", "{");
        File.WriteAllText(Path.Combine(dir.FullName, "2026-12-12.json.tmp"), "{");
        Assert.Null(Store.Release(Date));
        Assert.Equal(draft.Version, Store.Read(Date)?.Version);
        Store.Tick(Early.AddHours(1), list);
        var bytes = File.ReadAllBytes(FileName);
        Store.Tick(Early.AddHours(2), Shortlist.Unconfirmed(Date));
        Assert.Equal(bytes, File.ReadAllBytes(FileName));
        Assert.Equal("published", Store.Read(Date)?.Status);
    }

    [Fact]
    public void PersistentContentionFailsWithoutEditing()
    {
        var draft = Store.Tick(Early, Shortlist.Quiet(Date));
        using var guard = File.Open(Path.Combine(dir.FullName, ".lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Throws<IOException>(() => Store.Choose(Early, draft.Version, "hold", draft.Revision));
        Assert.Equal(draft.Decision, Store.Read(Date)?.Decision);
    }

    [Fact]
    public void FinalCheckCannotCommitAfterCutoff()
    {
        var time = Early.Date.AddHours(9);
        Store.Tick(() =>
        {
            var now = time;
            time = time.AddMinutes(1);
            return now;
        }, Shortlist.Quiet(Date), true);
        Assert.Null(Store.Release(Date));
    }

    [Fact]
    public async Task HoldWaitsForBusyStoreAndSurvivesRestart()
    {
        var list = Shortlist.Quiet(Date);
        var draft = Store.Tick(Early, list);
        using var guard = File.Open(Path.Combine(dir.FullName, ".lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var hold = Task.Run(() => Store.Choose(Early, draft.Version, "hold", draft.Revision));
        await Task.Delay(100);
        guard.Dispose();
        Assert.Equal("held", (await hold).Status);
        Assert.Equal("held", Store.Tick(Early.AddHours(1), list).Status);
        Assert.Equal("held", Store.Tick(Early.Date.AddHours(9), list, true).Status);
        Assert.Null(Store.Release(Date));
    }
}
