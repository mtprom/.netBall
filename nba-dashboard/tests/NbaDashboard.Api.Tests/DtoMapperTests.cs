using NbaDashboard.Api.DTOs;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Api.Tests;

public class DtoMapperTests
{
    private readonly DtoMapper _mapper = new();
    private static readonly Player Player = new() { FirstName = "Sam", LastName = "Rivers", Position = "G", JerseyNumber = "7" };

    // Fails when a field is added to a DTO and not to the mapper.
    [Fact]
    public void EveryField_IsCopied()
    {
        AssertCopied<TeamDto>(Fill(new Team()));
        // The live feed fills the last two. A stored game has neither.
        AssertCopied<GameDto>(Fill(new Game()), nameof(GameDto.Date), nameof(GameDto.Tipoff), nameof(GameDto.NeutralSite));
        AssertCopied<PlayerGameStatsDto>(Fill(new PlayerGameStats { Player = Player }), nameof(PlayerGameStatsDto.PlayerName));
        AssertCopied<PlayerSeasonAvgDto>(Fill(new PlayerSeasonStats { Player = Player }), nameof(PlayerSeasonAvgDto.PlayerName));
    }

    [Fact]
    public void ComputedFields_KeepTheirFormat()
    {
        var game = _mapper.Map<GameDto>(new Game { Date = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) });
        Assert.Equal("2026-01-02T00:00:00.0000000Z", game.Date);
        Assert.Equal("Sam Rivers", _mapper.Map<PlayerGameStatsDto>(new PlayerGameStats { Player = Player }).PlayerName);
        Assert.Equal("Sam Rivers", _mapper.Map<PlayerSeasonAvgDto>(new PlayerSeasonStats { Player = Player }).PlayerName);
    }

    [Fact]
    public void MissingEntity_MapsToNull() => Assert.Null(_mapper.Map<TeamDto>(null));

    private void AssertCopied<T>(object source, params string[] computed) where T : class
    {
        var dto = _mapper.Map<T>(source);
        foreach (var field in typeof(T).GetProperties().Where(p => !computed.Contains(p.Name)))
        {
            var from = source.GetType().GetProperty(field.Name) is { } same ? (same, source)
                : (typeof(Player).GetProperty(field.Name)!, Player);
            Assert.Equal((field.Name, from.Item1.GetValue(from.Item2)), (field.Name, field.GetValue(dto)));
        }
    }

    // A different value in every number and string, so swapped fields fail too.
    private static T Fill<T>(T entity)
    {
        var next = 1;
        foreach (var field in typeof(T).GetProperties())
        {
            object? value = field.PropertyType == typeof(int) ? next++
                : field.PropertyType == typeof(decimal) ? next++ + 0.5m
                : field.PropertyType == typeof(string) ? "value " + next++ : null;
            if (value is not null) field.SetValue(entity, value);
        }
        return entity;
    }
}
