using NbaDashboard.Infrastructure.History;

if (args.Length != 3)
{
    System.Console.Error.WriteLine("Usage: History snapshot.json sha256 report.json");
    return 2;
}

HistoricalOfflineBatch.Run(args[0], args[1], args[2]);
return 0;
