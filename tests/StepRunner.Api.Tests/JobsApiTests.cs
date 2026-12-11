using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StepRunner.Api;

namespace StepRunner.Api.Tests;

public sealed class FakeJobQueue : IJobQueue
{
    public List<SubmitJobRequest> Sent { get; } = new();

    public Task EnqueueAsync(SubmitJobRequest job, CancellationToken ct)
    {
        Sent.Add(job);
        return Task.CompletedTask;
    }
}

public sealed class FakeResultStore : IJobResultStore
{
    public Dictionary<string, List<JobAttempt>> Data { get; } = new();

    public Task<IReadOnlyList<JobAttempt>> GetAttemptsAsync(string jobId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<JobAttempt>>(
            Data.TryGetValue(jobId, out var attempts) ? attempts : new List<JobAttempt>());
}

public class JobsApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly FakeJobQueue _queue = new();
    private readonly FakeResultStore _results = new();
    private readonly HttpClient _client;

    public JobsApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        _client = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.AddSingleton<IJobQueue>(_queue);
            services.AddSingleton<IJobResultStore>(_results);
        })).CreateClient();
    }

    [Fact]
    public async Task Health_ReturnsOk()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PostJob_Valid_Returns202_AndQueuesMessage()
    {
        var response = await _client.PostAsJsonAsync("/jobs", new
        {
            jobId = "api-001",
            variables = new Dictionary<string, string> { ["CarrierName"] = "Acme Hauling" }
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("/jobs/api-001", response.Headers.Location?.ToString());
        var sent = Assert.Single(_queue.Sent);
        Assert.Equal("api-001", sent.JobId);
        Assert.Equal("Acme Hauling", sent.Variables["CarrierName"]);
    }

    [Fact]
    public async Task PostJob_WithoutJobId_GeneratesOne()
    {
        var response = await _client.PostAsJsonAsync("/jobs", new { });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(8, Assert.Single(_queue.Sent).JobId!.Length);
    }

    [Theory]
    [InlineData("""{ "stepsFile": "../secrets.json" }""")]
    [InlineData("""{ "stepsFile": "steps.txt" }""")]
    [InlineData("""{ "startPage": "../../etc/passwd" }""")]
    [InlineData("""{ "jobId": "bad id with spaces" }""")]
    public async Task PostJob_InvalidInput_Returns400_AndQueuesNothing(string json)
    {
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await _client.PostAsync("/jobs", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_queue.Sent);
    }

    [Fact]
    public async Task GetJob_Unknown_Returns404()
    {
        var response = await _client.GetAsync("/jobs/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetJob_ReturnsLatestAttemptStatus()
    {
        _results.Data["kv-002"] =
        [
            new JobAttempt(1, "Failed", 120, "Credential error: 404 SecretNotFound", null),
            new JobAttempt(2, "Succeeded", 4200, "", null)
        ];

        var body = await _client.GetFromJsonAsync<JsonElement>("/jobs/kv-002");

        Assert.Equal("Succeeded", body.GetProperty("status").GetString());
        Assert.Equal(2, body.GetProperty("attempts").GetArrayLength());
    }

    [Fact]
    public async Task Jobs_RequireApiKey_WhenConfigured()
    {
        var client = _factory.WithWebHostBuilder(host =>
        {
            host.UseSetting("API_KEY", "test-key");
            host.ConfigureTestServices(services =>
            {
                services.AddSingleton<IJobQueue>(_queue);
                services.AddSingleton<IJobResultStore>(_results);
            });
        }).CreateClient();

        var withoutKey = await client.GetAsync("/jobs/anything");
        Assert.Equal(HttpStatusCode.Unauthorized, withoutKey.StatusCode);

        client.DefaultRequestHeaders.Add("X-Api-Key", "test-key");
        var withKey = await client.GetAsync("/jobs/anything");
        Assert.Equal(HttpStatusCode.NotFound, withKey.StatusCode); // got past the key check
    }
}