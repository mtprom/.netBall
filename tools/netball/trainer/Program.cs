using System.Globalization;
using System.Net;
using System.Text.Json;
using NbaDashboard.Infrastructure.History;

try
{
    if (args is ["serve", var session, var dist, var cert, var key])
    {
        var token = Environment.GetEnvironmentVariable("Trainer__OwnerToken");
        if (token is not { Length: >= 32 } || string.IsNullOrWhiteSpace(token) || !File.Exists(session))
            throw new InvalidDataException("Expected a prepared session and Trainer__OwnerToken.");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = Path.GetFullPath(dist) });
        builder.Configuration["Trainer:File"] = Path.GetFullPath(session);
        builder.Configuration["Trainer:OwnerToken"] = token;
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.Configure(new ConfigurationBuilder().Build());
            server.Listen(IPAddress.Loopback, 7443, listener => listener.UseHttps(System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPemFile(cert, key)));
        });
        var app = builder.Build();
        app.MapPrivateTrainer();
        app.UseWhen(ctx => ctx.Request.Path == "/trainer.html" || ctx.Request.Path.StartsWithSegments("/assets"),
            branch => branch.UseStaticFiles());
        await app.RunAsync();
        return 0;
    }

    var json = new JsonSerializerOptions { WriteIndented = true };
    void Show(ApprovedReview? active) => Console.WriteLine(JsonSerializer.Serialize(new
    {
        OfflineVersion = active?.Id ?? "baseline", Approval = active
    }, json));

    if (args is ["status", var statusFile])
    {
        Show(new TrainerStore(statusFile).Active());
        return 0;
    }
    if (args is ["rollback", var rollbackFile, var activeId])
    {
        Show(new TrainerStore(rollbackFile).Rollback(activeId));
        return 0;
    }

    if (args is [var action, var snapshot, var hash, var date, var file, ..] &&
        ((action == "prepare" || action == "approve") && args.Length == 6 || action == "review" && args.Length == 5))
    {
        var cutoff = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var editions = HistoricalOfflineBatch.TrainerEditions(snapshot, hash);
        var batch = new TrainerBatch(editions, cutoff);
        var store = new TrainerStore(Path.GetFullPath(file));
        if (action == "prepare")
        {
            var names = JsonSerializer.Deserialize<Dictionary<int, string>>(File.ReadAllBytes(args[5]))!;
            batch.Prepare(store, id => names[id]);
            Console.WriteLine($"Prepared {store.Execute()!.Pairs.Length} pairs.");
        }
        else
        {
            var (review, id) = store.Review(batch, editions.First().Coverage.StagedSourceVersion,
                hash, cutoff, action == "approve" ? args[5] : null);
            if (action == "approve") Show(store.Active());
            else Console.WriteLine(JsonSerializer.Serialize(new { review.Source, review.SnapshotSha256,
                review.EvaluationStart, review.Revision, review.Decisions, review.Review, ApprovalId = id }, json));
        }
        return 0;
    }
    Console.Error.WriteLine("Trainer prepare SNAPSHOT SHA256 YYYY-MM-DD SESSION NAMES | serve SESSION DIST CERT KEY | review SNAPSHOT SHA256 YYYY-MM-DD SESSION | approve SNAPSHOT SHA256 YYYY-MM-DD SESSION ID | status SESSION | rollback SESSION ID");
    return 2;
}
catch (InvalidDataException error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
