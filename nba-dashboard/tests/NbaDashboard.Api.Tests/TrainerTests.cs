using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NbaDashboard.Infrastructure.History;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class TrainerTests : IDisposable
{
    private const string Endpoint = "/api/private/trainer";
    private readonly string token = Guid.NewGuid().ToString("N");
    private readonly string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    private WebApplicationFactory<Program> Host(string key) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Testing").UseSetting("Trainer:OwnerToken", key).UseSetting("Trainer:File", path));

    private static HttpClient Client(WebApplicationFactory<Program> host, string scheme = "https") =>
        host.CreateClient(new() { BaseAddress = new Uri($"{scheme}://localhost") });

    [Fact]
    public async Task DeniesUnauthenticatedReadsAndWritesBeforeOpeningFile()
    {
        using var disabled = Host("");
        using var off = Client(disabled);
        Assert.Equal(HttpStatusCode.NotFound, (await off.GetAsync(Endpoint)).StatusCode);
        using var host = Host(token);
        using var client = Client(host);
        client.DefaultRequestHeaders.Add("Origin", "https://other.example");
        foreach (var key in new[] { null, Guid.NewGuid().ToString("N") })
        {
            client.DefaultRequestHeaders.Authorization = key == null ? null : new("Bearer", key);
            foreach (var response in new[] { await client.GetAsync(Endpoint), await client.PostAsJsonAsync(Endpoint, new {}) })
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            }
        }
        using var insecure = Client(host, "http");
        insecure.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.NotFound, (await insecure.GetAsync(Endpoint)).StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task SavesDisplayedOrderAndResumesAfterRestart(int draw)
    {
        var trials = ScoringReplayTests.PracticeTrials(draw);
        new TrainerStore(path).Prepare(trials.Select(t => (t, "control", "baseline")));
        JsonNode saved;
        using (var host = Host(token))
        using (var client = Client(host))
        {
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
            var result = await client.GetAsync(Endpoint);
            Assert.True(result.Headers.CacheControl?.NoStore);
            var state = JsonNode.Parse(await result.Content.ReadAsStringAsync())!;
            Assert.True(JsonNode.DeepEquals(state["pairs"], System.Text.Json.JsonSerializer.SerializeToNode(
                trials, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))));
            Assert.Equal(3, state.AsObject().Count);
            var revision = state["revision"]!.GetValue<Guid>();
            var vote = new { requestId = Guid.NewGuid(), revision, trialIndex = 0, choice = "Left" };
            async Task<HttpStatusCode> Post(object data) => (await client.PostAsJsonAsync(Endpoint, data)).StatusCode;
            Assert.Equal(HttpStatusCode.BadRequest, await Post(vote with { choice = "1" }));
            Assert.Equal(HttpStatusCode.BadRequest, await Post(vote with { trialIndex = 1 }));
            Assert.Equal(HttpStatusCode.BadRequest, await Post(new { vote.requestId, revision, trialIndex = 0, choice = "Left", swapped = true }));
            Assert.Equal(HttpStatusCode.OK, await Post(vote));
            Assert.Equal(HttpStatusCode.OK, await Post(vote));
            Assert.Equal(HttpStatusCode.Conflict, await Post(vote with { choice = "Right" }));
            Assert.Equal(HttpStatusCode.Conflict, await Post(vote with { requestId = Guid.NewGuid() }));
            var second = new { requestId = Guid.NewGuid(), revision = vote.requestId, trialIndex = 1, choice = "Right" };
            Assert.Equal(HttpStatusCode.OK, await Post(second));
            var feedback = new { requestId = Guid.NewGuid(), revision = second.requestId, trialIndex = 1,
                reason = 6, leftFlags = 9, rightFlags = 2 };
            Assert.Equal(HttpStatusCode.BadRequest, await Post(feedback with { leftFlags = 16 }));
            Assert.Equal(HttpStatusCode.BadRequest, await Post(feedback with { trialIndex = 0 }));
            Assert.Equal(HttpStatusCode.OK, await Post(feedback));
            saved = (await client.GetFromJsonAsync<JsonNode>(Endpoint))!;
            Assert.Equal(2, saved["decisions"]!.AsArray().Count);
            Assert.Equal(6, saved["decisions"]![1]!["reason"]!.GetValue<int>());
        }
        using var restarted = Host(token);
        using var fresh = Client(restarted);
        fresh.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.True(JsonNode.DeepEquals(saved, await fresh.GetFromJsonAsync<JsonNode>(Endpoint)));
        var events = new TrainerStore(path).Decisions();
        Assert.Equal(2, events.Count);
        for (int i = 0; i < 2; i++)
        {
            var expected = trials[i].Decide(i == 0 ? TrialChoice.Left : TrialChoice.Right,
                "control", "baseline", events[i].DecidedAtUtc);
            Assert.Equal(expected.Left, events[i].Left);
            Assert.Equal(expected.Right, events[i].Right);
            Assert.Equal(expected.WinningRevision, events[i].WinningRevision);
            Assert.Equal(draw == 1, events[i].Swapped);
            Assert.Equal(i == 1, events[i].Anonymous);
        }
        Assert.Null(events[0].Reason);
        Assert.Equal(PreferenceReason.RepresentationOfTheNight, events[1].Reason);
        Assert.Equal((DiscoveryFlags)9, events[1].LeftFlags);
        Assert.Equal(DiscoveryFlags.MisleadingComparison, events[1].RightFlags);
    }

    public void Dispose() => File.Delete(path);
}
