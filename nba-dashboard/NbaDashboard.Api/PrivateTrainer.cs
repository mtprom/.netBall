using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NbaDashboard.Infrastructure.History;

internal static class PrivateTrainer
{
    // Branch before public CORS and authenticate before binding any command.
    public static void MapPrivateTrainer(this WebApplication app)
    {
        var token = app.Configuration["Trainer:OwnerToken"];
        var path = app.Configuration["Trainer:File"];
        if (token is not { Length: >= 32 } || string.IsNullOrWhiteSpace(token) ||
            path == null || !Path.IsPathFullyQualified(path)) return;

        var expected = Encoding.UTF8.GetBytes("Bearer " + token);
        var store = new TrainerStore(path);
        app.Map("/api/private/trainer", branch => branch.Run(async context =>
        {
            var request = context.Request;
            var response = context.Response;
            response.Headers.CacheControl = "no-store";
            if (!request.IsHttps || request.Path.HasValue)
            {
                response.StatusCode = 404;
                return;
            }
            if (!CryptographicOperations.FixedTimeEquals(expected,
                Encoding.UTF8.GetBytes(request.Headers.Authorization.ToString())))
            {
                response.StatusCode = 401;
                return;
            }

            try
            {
                TrainerCommand? command = null;
                if (HttpMethods.IsPost(request.Method))
                {
                    if (!request.HasJsonContentType()) { response.StatusCode = 415; return; }
                    command = await request.ReadFromJsonAsync<TrainerCommand>() ?? throw new JsonException();
                }
                else if (!HttpMethods.IsGet(request.Method)) { response.StatusCode = 405; return; }

                var state = store.Execute(command);
                if (state == null) response.StatusCode = 409;
                else await response.WriteAsJsonAsync(state);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                response.StatusCode = 400;
            }
        }));
    }
}
