namespace NbaDashboard.Core;

public static class TeamMinutes
{
    /// <summary>
    /// Five players for 48 minutes is 240, and each overtime adds 25. Both teams must agree, within two
    /// minutes for rounding. Anything else means player rows are missing, and the answer is unknown.
    /// </summary>
    public static int? Overtimes(decimal homeMinutes, decimal visitorMinutes)
    {
        static int? Count(decimal total)
        {
            var periods = (int)Math.Round((total - 240m) / 25m, MidpointRounding.AwayFromZero);
            return periods >= 0 && Math.Abs(total - 240m - periods * 25m) <= 2m ? periods : null;
        }
        var home = Count(homeMinutes);
        return home == Count(visitorMinutes) ? home : null;
    }
}
