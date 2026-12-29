using NbaDashboard.Api.DTOs;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Api.Tests;

public class MappingTests
{
    private static readonly Player Player = new() { FirstName = "Sam", LastName = "Rivers", Position = "G", JerseyNumber = "7" };

    // Fails when a field is added to a DTO and not to the mapper.
    [Fact]
    public void EveryField_IsCopied()
    {
        AssertCopied(Fill(new Team()), e => e.ToDto());
        AssertCopied(Fill(new Game()), e => e.ToDto(), nameof(GameDto.Date), nameof(GameDto.Tipoff), nameof(GameDto.NeutralSite));
        AssertCopied(Fill(new PlayerGameStats { Player = Player }), e => e.ToDto(), nameof(PlayerGameStatsDto.PlayerName));
        AssertCopied(Fill(new PlayerSeasonStats { Player = Player }), e => e.ToDto(), nameof(PlayerSeasonAvgDto.PlayerName));
    }

    [Fact]
    public void ComputedFields_KeepTheirFormat()
    {
        var game = new Game { Date = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) }.ToDto();
        Assert.Equal("2026-01-02T00:00:00.0000000Z", game.Date);
        Assert.Equal("Sam Rivers", new PlayerGameStats { Player = Player }.ToDto().PlayerName);
        Assert.Equal("Sam Rivers", new PlayerSeasonStats { Player = Player }.ToDto().PlayerName);
    }

    private static void AssertCopied<TEntity, T>(TEntity source, Func<TEntity, T> map, params string[] computed) where TEntity : class
    {
        var dto = map(source);
        foreach (var field in typeof(T).GetProperties().Where(p => !computed.Contains(p.Name)))
        {
            var from = typeof(TEntity).GetProperty(field.Name) is { } same ? (same, (object)source)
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
