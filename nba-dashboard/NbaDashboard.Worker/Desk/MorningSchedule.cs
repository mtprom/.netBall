using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Worker.Desk;

public static class MorningSchedule
{
    private static FileStream? Acquire(string root, bool report)
    {
        try
        {
            return File.Open(Path.Combine(root, ".morning.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) when (report)
        {
            Console.Error.WriteLine("Morning lock unavailable. Checking publication read-only.");
            return null;
        }
    }

    public static async Task<int> Run(string root, Func<DateTime> clock, Func<string, Task<int>> run)
    {
        var local = clock();
        var date = DateOnly.FromDateTime(local);
        // A container can take a while to start. The 09:00 check has only its own minute.
        var late = local.Hour < 9 ? local.Minute % 15 : 0;
        var slot = local.Hour * 100 + local.Minute - late;
        if (slot is < 600 or > 900 || slot % 100 % 15 != 0 || slot == 615) return 0;
        if (late > 5)
        {
            Console.Error.WriteLine($"{local:yyyy-MM-dd HH:mm} is too late for the {slot:0000} run. The next one retries.");
            return 1;
        }

        // Keep the lock inside the worker even if the Compose client disconnects.
        using var guard = Acquire(root, slot == 900);
        var store = new EditionStore(root, EditionSource.Nba);
        if (store.Release(date) is { } release)
        {
            Console.WriteLine($"{date:yyyy-MM-dd} published {release.Status}");
            return 0;
        }
        if (slot == 900)
        {
            if (guard != null && store.Read(date)?.Decision != "hold")
            {
                await run("tick");
                if (store.Release(date) is { } final)
                {
                    Console.WriteLine($"{date:yyyy-MM-dd} published {final.Status}");
                    return 0;
                }
            }
            var draft = store.Read(date);
            var held = draft?.Decision == "hold";
            Console.Error.WriteLine($"{date:yyyy-MM-dd} {(held ? "held" : "gap")} {draft?.List.Blocker}");
            return held ? 2 : 3;
        }

        if (slot == 600) return await run("sync-yesterday");
        // While last night is incomplete, every run fetches what is still missing.
        // A checked night that simply had no story is not incomplete.
        var saved = store.Read(date);
        var incomplete = slot >= 645 && saved?.Status is null or "waiting" && saved?.List is not { Reason: null, Finals: not null };
        var refresh = slot == 745 || incomplete ? await run("sync-yesterday") : 0;
        var retry = clock();
        if (DateOnly.FromDateTime(retry) != date || retry.Hour >= 9) return 1;
        var tick = await run("tick");
        return tick == 0 ? refresh : tick;
    }
}
