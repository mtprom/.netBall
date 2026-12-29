using System.Collections.Concurrent;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Core;
using NbaDashboard.Infrastructure.NbaStats;

namespace NbaDashboard.Api.Live;

/// <summary>
/// Today's games from the NBA's v3 feeds, held in memory. Off unless NbaStats:LiveFeed is true.
/// Visitors never cause more than one request a minute for the slate, or one every two minutes for a game.
/// A failed request keeps the last answer with its own time, so the page can call it delayed. With no
/// answer at all everything here returns null and the pages work as they did without it.
/// </summary>
public sealed class LiveGames(IServiceScopeFactory scopes, TimeProvider time, IConfiguration config, ILogger<LiveGames> logger)
{
    private static readonly TimeSpan SlateLife = TimeSpan.FromMinutes(1), GameLife = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan QuietLife = TimeSpan.FromMinutes(15), PartLife = TimeSpan.FromMinutes(5), Keep = TimeSpan.FromHours(30);
    /// <summary>Older scores must not replace the ones another source gave.</summary>
    private static readonly TimeSpan ScoreLife = TimeSpan.FromMinutes(20);
    /// <summary>Longer than one request with the client's own pause, shorter than the web server's limit.</summary>
    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(12);

    private readonly IServiceScopeFactory _scopes = scopes;
    private readonly ILogger _logger = logger;
    private readonly bool _on = config.GetValue<bool>("NbaStats:LiveFeed");
    private readonly ConcurrentDictionary<DateOnly, Feed<ProviderSlate>> _slates = new();
    private readonly ConcurrentDictionary<string, Feed<ProviderGame>> _games = new();
    /// <summary>The last reading of each game. One the newest slate garbled keeps its earlier score and time.</summary>
    private readonly ConcurrentDictionary<string, Reading<ProviderGame>> _seen = new();
    /// <summary>One summary at a time. The NBA client has a single queue, and the slate must not wait behind a dozen.</summary>
    private readonly SemaphoreSlim _oneSummary = new(1, 1);

    /// <summary>How long the feed must insist before a game goes back, say from final to under way.</summary>
    private static readonly TimeSpan Insist = TimeSpan.FromMinutes(5);

    public sealed record Reading<T>(T Value, DateTime At);
    public bool On => _on;

    private DateTime Now => time.GetUtcNow().UtcDateTime;
    // Late games run past midnight Eastern and still belong to the day they started.
    private DateOnly Day => NbaCalendar.DayOf(Now.AddHours(-4));

    private Feed<ProviderSlate> Slate(DateOnly day)
    {
        foreach (var old in _slates.Keys.Where(key => key.DayNumber < day.DayNumber - 1)) _slates.TryRemove(old, out _);
        foreach (var (id, feed) in _games) if (Now - feed.Made > Keep) _games.TryRemove(id, out _);
        foreach (var (id, reading) in _seen) if (Now - reading.At > Keep) _seen.TryRemove(id, out _);

        var slate = _slates.GetOrAdd(day, _ => new(Now));
        slate.Refresh(this, (nba, ct) => ProviderFeed.ScoreboardAsync(nba, day, ct), Life, $"scoreboard {day:yyyy-MM-dd}",
            read => { foreach (var game in read.Value.Games) Remember(new(game, read.At)); });
        return slate;
    }

    private static int Progress(string status) => status switch { ProviderFeed.Final => 2, ProviderFeed.InProgress => 1, _ => 0 };

    /// <summary>One lagging reply must not reopen a finished game. A feed that keeps saying so is a correction.</summary>
    private void Remember(Reading<ProviderGame> reading) => _seen.AddOrUpdate(reading.Value.Id, reading, (_, held) =>
        Progress(reading.Value.Status) < Progress(held.Value.Status) && reading.At - held.At < Insist ? held : reading);

    /// <summary>Often while a game is on or due, otherwise until the next tipoff.</summary>
    private TimeSpan Life(ProviderSlate slate)
    {
        if (slate.Games.Any(g => g.Status == ProviderFeed.InProgress)) return SlateLife;
        var quiet = slate.AllRead ? QuietLife : PartLife;
        var waiting = slate.Games.Where(g => g.Status == ProviderFeed.Scheduled && g.Tipoff != null).Select(g => g.Tipoff!.Value - Now).ToList();
        if (waiting.Count == 0) return quiet;
        var next = waiting.Min();
        return next < SlateLife ? SlateLife : next < quiet ? next : quiet;
    }

    /// <summary>A listed game with its scores, or null when the feed is off, failing or does not list it.</summary>
    public async Task<Reading<ProviderGame>?> FindAsync(string id, CancellationToken ct)
    {
        if (!_on) return null;
        await FreshAsync(Slate(Day), ct);
        if (!_seen.TryGetValue(id, out var listed)) return null;
        var game = listed.Value;
        if (game.HomePeriods.Count > 0 || game.Status is not (ProviderFeed.InProgress or ProviderFeed.Final)) return listed;

        // Only for a game on the slate, so a made-up address cannot cause a request.
        var detail = _games.GetOrAdd(id, _ => new(Now));
        // A finished game is settled once both answers agree on the score.
        if (!(game.Status == ProviderFeed.Final && Fits(detail.Last)))
            detail.Refresh(this, (nba, token) => ProviderFeed.SummaryAsync(nba, id, token), _ => GameLife, $"summary {id}", gate: _oneSummary);
        // The summary is one moment's score, clock and periods. Mixing it with another moment would not add up.
        return detail.Last is { } summary && Fits(summary)
            ? summary with { Value = summary.Value with { NeutralSite = game.NeutralSite ?? summary.Value.NeutralSite } } : listed;

        bool Fits(Reading<ProviderGame>? r) => r is { Value.HomePeriods.Count: > 0 } && (game.Status == ProviderFeed.Final
            ? (r.Value.Status, r.Value.HomeScore, r.Value.VisitorScore) == (game.Status, game.HomeScore, game.VisitorScore)
            : listed.At - r.At <= GameLife + SlateLife);
    }

    /// <summary>Today's whole list, or null when the feed is off, failing, old or only partly read.</summary>
    public async Task<IReadOnlyList<ProviderGame>?> SlateAsync(DateOnly today, CancellationToken ct)
    {
        if (!_on) return null;
        var slate = Slate(today);
        await FreshAsync(slate, ct);
        return slate.Last is { Value.AllRead: true } last && Now - last.At <= ScoreLife
            ? last.Value.Games.Select(g => _seen.TryGetValue(g.Id, out var held) ? held.Value : g).ToList() : null;
    }

    /// <summary>Waits for a request under way when there is no answer yet, or only one from a quiet hour ago.</summary>
    private async Task FreshAsync(Feed<ProviderSlate> slate, CancellationToken ct)
    {
        if (slate.Last is not { } last || Now - last.At > ScoreLife) await slate.Answer(FirstWait, ct);
    }

    /// <summary>
    /// Adds tip times, neutral sites and postponements to today's games, and scores when they are
    /// recent and further along or newer than the list's own.
    /// Never waits. The list comes back unchanged when the feed has nothing.
    /// </summary>
    public List<UpcomingGameDto> AddTo(List<UpcomingGameDto> games, DateOnly today, DateTime gamesReadAt)
    {
        if (!_on || Slate(today).Last == null) return games;
        return games.Select(entry =>
        {
            if (!_seen.TryGetValue(entry.Game.Id, out var reading)) return entry;
            var live = reading.Value;
            // The older list calls a postponed or untimed game "In Progress" at 0-0, so without points it has not started.
            var listed = entry.Game.Status == ProviderFeed.InProgress && entry.Game.HomeScore + entry.Game.VisitorScore == 0 ? 0 : Progress(entry.Game.Status);
            var step = Progress(live.Status) - listed;
            // Whichever is further along wins, then whichever is newer. A final never goes back to a game under way.
            var scores = listed == 0 && live.Status == ProviderFeed.Postponed
                || Now - reading.At <= ScoreLife && (listed == 0 || step > 0 || step == 0 && reading.At > gamesReadAt);
            return new UpcomingGameDto
            {
                HomeTeam = entry.HomeTeam,
                VisitorTeam = entry.VisitorTeam,
                Game = new GameDto
                {
                    Id = entry.Game.Id, Date = entry.Game.Date, Arena = entry.Game.Arena,
                    HomeTeamId = entry.Game.HomeTeamId, VisitorTeamId = entry.Game.VisitorTeamId,
                    Status = scores ? live.Status : entry.Game.Status,
                    HomeScore = scores ? live.HomeScore ?? 0 : entry.Game.HomeScore,
                    VisitorScore = scores ? live.VisitorScore ?? 0 : entry.Game.VisitorScore,
                    Tipoff = live.Tipoff,
                    NeutralSite = live.NeutralSite,
                },
            };
        }).ToList();
    }

    /// <summary>The newest answer to one request, and when to ask again. One request at a time.</summary>
    private sealed class Feed<T>(DateTime made) where T : class
    {
        private static readonly TimeSpan Backoff = TimeSpan.FromMinutes(2), LongBackoff = TimeSpan.FromMinutes(15);
        private readonly object _gate = new();
        private Task _running = Task.CompletedTask;
        private DateTime _next = DateTime.MinValue;
        private int _failures;

        public DateTime Made { get; } = made;
        public Reading<T>? Last { get; private set; }

        public void Refresh(LiveGames owner, Func<NbaStatsClient, CancellationToken, Task<T?>> load, Func<T, TimeSpan> life, string what,
            Action<Reading<T>>? read = null, SemaphoreSlim? gate = null)
        {
            lock (_gate)
            {
                if (!_running.IsCompleted || owner.Now < _next) return;
                _running = Task.Run(async () =>
                {
                    if (gate != null) await gate.WaitAsync();
                    var asked = owner.Now;
                    T? value = null;
                    try
                    {
                        // Not tied to a visitor. The answer is for everyone.
                        await using var scope = owner._scopes.CreateAsyncScope();
                        value = await load(scope.ServiceProvider.GetRequiredService<NbaStatsClient>(), CancellationToken.None);
                        if (value == null) owner._logger.LogWarning("The NBA returned no readable {What}", what);
                    }
                    catch (Exception ex)
                    {
                        owner._logger.LogWarning(ex, "Failed to load the {What}", what);
                    }
                    finally
                    {
                        gate?.Release();
                    }
                    lock (_gate)
                    {
                        if (value != null)
                        {
                            Last = new(value, asked);
                            read?.Invoke(Last);
                        }
                        _failures = value == null ? _failures + 1 : 0;
                        _next = owner.Now + (value != null ? life(value) : _failures < 3 ? Backoff : LongBackoff);
                    }
                });
            }
        }

        public async Task Answer(TimeSpan wait, CancellationToken ct)
        {
            Task running;
            lock (_gate) running = _running;
            try { await running.WaitAsync(wait, ct); }
            catch (TimeoutException) { }
        }
    }
}
