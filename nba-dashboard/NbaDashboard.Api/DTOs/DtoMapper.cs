using NbaDashboard.Core.Entities;

namespace NbaDashboard.Api.DTOs;

public interface IMapper
{
    T Map<T>(object? source) where T : class;
}

/// <summary>Copies stored entities into response DTOs. A missing entity maps to null.</summary>
public class DtoMapper : IMapper
{
    public T Map<T>(object? source) where T : class
    {
        object? result = source switch
        {
            null => null,
            Team team => Map(team),
            Game game => Map(game),
            PlayerGameStats stats => Map(stats),
            PlayerSeasonStats stats => Map(stats),
            _ => throw new InvalidOperationException($"No mapping from {source.GetType().Name}."),
        };
        return (T)result!;
    }

    private static TeamDto Map(Team s) => new()
    {
        Id = s.Id,
        Name = s.Name,
        FullName = s.FullName,
        Abbreviation = s.Abbreviation,
        City = s.City,
        Conference = s.Conference,
        Division = s.Division,
    };

    private static GameDto Map(Game s) => new()
    {
        Id = s.Id,
        Date = s.Date.ToString("O"),
        Status = s.Status,
        HomeTeamId = s.HomeTeamId,
        VisitorTeamId = s.VisitorTeamId,
        HomeScore = s.HomeScore,
        VisitorScore = s.VisitorScore,
        Arena = s.Arena,
    };

    private static PlayerGameStatsDto Map(PlayerGameStats s) => new()
    {
        PlayerId = s.PlayerId,
        PlayerName = s.Player.FirstName + " " + s.Player.LastName,
        Position = s.Player.Position,
        JerseyNumber = s.Player.JerseyNumber,
        Minutes = s.Minutes,
        Points = s.Points,
        Rebounds = s.Rebounds,
        Assists = s.Assists,
        Steals = s.Steals,
        Blocks = s.Blocks,
        Turnovers = s.Turnovers,
        FieldGoalsMade = s.FieldGoalsMade,
        FieldGoalsAttempted = s.FieldGoalsAttempted,
        FieldGoalPct = s.FieldGoalPct,
        ThreePointersMade = s.ThreePointersMade,
        ThreePointersAttempted = s.ThreePointersAttempted,
        ThreePointPct = s.ThreePointPct,
        FreeThrowsMade = s.FreeThrowsMade,
        FreeThrowsAttempted = s.FreeThrowsAttempted,
        FreeThrowPct = s.FreeThrowPct,
        PlusMinus = s.PlusMinus,
    };

    private static PlayerSeasonAvgDto Map(PlayerSeasonStats s) => new()
    {
        PlayerId = s.PlayerId,
        PlayerName = s.Player.FirstName + " " + s.Player.LastName,
        Position = s.Player.Position,
        JerseyNumber = s.Player.JerseyNumber,
        GamesPlayed = s.GamesPlayed,
        PtsAvg = s.PtsAvg,
        RebAvg = s.RebAvg,
        AstAvg = s.AstAvg,
        StlAvg = s.StlAvg,
        BlkAvg = s.BlkAvg,
        FgPct = s.FgPct,
        Fg3Pct = s.Fg3Pct,
        TsPct = s.TsPct,
    };
}
