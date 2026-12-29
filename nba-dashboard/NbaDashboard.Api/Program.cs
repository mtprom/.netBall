using Microsoft.EntityFrameworkCore;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Live;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LiveGames>();

builder.Services.AddHttpClient<NbaStatsClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
}).ConfigurePrimaryHttpMessageHandler(() =>
{
    var handler = new HttpClientHandler();
    NbaStatsHeaders.ConfigureHandler(handler);
    return handler;
});

var app = builder.Build();

// Logs the exception with its request, and tells the visitor nothing else.
app.UseExceptionHandler(error => error.Run(context =>
    context.Response.WriteAsJsonAsync(new { error = "This could not be loaded" })));

// Migrate before listening (skipped in the test environment, which uses SQLite). A failure stops the
// process, so the API never serves a database that doesn't match its code.
if (!app.Environment.IsEnvironment("Testing"))
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogCritical(ex, "Database migration failed. The API will not start.");
        throw;
    }
}

app.MapGet("/healthz", () => Results.Ok());
app.MapControllers();

app.Run();

// Make Program accessible to WebApplicationFactory in tests
public partial class Program { }
