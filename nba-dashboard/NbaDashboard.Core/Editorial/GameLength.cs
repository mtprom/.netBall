namespace NbaDashboard.Core.Editorial;

public static class GameLength
{
    /// <summary>
    /// Five players for 48 minutes is 240, and each overtime adds 25. Both teams must agree, within two
    /// minutes for rounding. Anything else is unknown.
    /// </summary>
    public static int? Overtimes(decimal homeMinutes, decimal visitorMinutes)
    {
        static int? Count(decimal total)
        {
            var periods = (int)Math.Round((total - 240m) / 25m, MidpointRounding.AwayFromZero);
            return periods >= 0 && Math.Abs(total - 240m - periods * 25m) <= 2m ? periods : null;
        }
        return Count(homeMinutes) is { } home && Count(visitorMinutes) == home ? home : null;
    }
}
