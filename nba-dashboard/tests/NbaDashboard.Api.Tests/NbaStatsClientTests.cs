using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using NbaDashboard.Infrastructure.NbaStats;

namespace NbaDashboard.Api.Tests;

public class NbaStatsClientTests
{
    // A visitor leaving mid-request used to keep the queue locked until a restart.
    // A stand-in curl keeps this away from the NBA.
    [Fact]
    public async Task ACancelledRequestGivesUpItsPlaceInTheQueue()
    {
        var folder = Directory.CreateTempSubdirectory();
        var path = Environment.GetEnvironmentVariable("PATH");
        var curl = Path.Combine(folder.FullName, "curl");
        await File.WriteAllTextAsync(curl, "#!/bin/sh\nexec sleep 3\n");
        File.SetUnixFileMode(curl, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Environment.SetEnvironmentVariable("PATH", $"{folder.FullName}{Path.PathSeparator}{path}");
            using var http = new HttpClient();
            using var visitor = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new NbaStatsClient(http, NullLogger<NbaStatsClient>.Instance).GetAsync<object>("nothing", ct: visitor.Token));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            folder.Delete(true);
        }
        var queue = (SemaphoreSlim)typeof(NbaStatsClient).GetField("_throttle", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Assert.Equal(1, queue.CurrentCount);
    }
}
