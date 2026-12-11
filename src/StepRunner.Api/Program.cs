using Azure.Core;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Queues;
using StepRunner.Api;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

string Required(string key) =>
    config[key] ?? throw new InvalidOperationException($"Missing configuration value '{key}'.");

// Same explicit choice as the worker: managed identity in Azure, your az login locally
builder.Services.AddSingleton<TokenCredential>(_ =>
    config["AZURE_CLIENT_ID"] is { } clientId
        ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
        : new AzureCliCredential());

// Azure clients are created only when first needed, so tests can swap them out
builder.Services.AddSingleton(sp =>
    new QueueClient(new Uri(Required("QUEUE_URL")), sp.GetRequiredService<TokenCredential>()));
builder.Services.AddSingleton(sp =>
    new TableClient(new Uri(Required("RESULTS_TABLE_URL")), "jobresults", sp.GetRequiredService<TokenCredential>()));

builder.Services.AddSingleton<IJobQueue, AzureJobQueue>();
builder.Services.AddSingleton<IJobResultStore, TableJobResultStore>();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Every /jobs endpoint requires the X-Api-Key header
var jobs = app.MapGroup("/jobs").AddEndpointFilter(async (context, next) =>
{
    string? expected = config["API_KEY"];
    if (string.IsNullOrEmpty(expected))
    {
        // Fail closed: only local development may run without a key
        return app.Environment.IsDevelopment()
            ? await next(context)
            : Results.Problem("API key is not configured.", statusCode: 500);
    }

    string provided = context.HttpContext.Request.Headers["X-Api-Key"].ToString();
    bool valid = CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected));

    return valid ? await next(context) : Results.Unauthorized();
});

jobs.MapPost("", async (SubmitJobRequest request, IJobQueue queue, CancellationToken ct) =>
{
    var errors = request.Validate();
    if (errors.Count > 0)
        return Results.ValidationProblem(errors);

    string jobId = request.JobId ?? Guid.NewGuid().ToString("N")[..8];
    await queue.EnqueueAsync(request with { JobId = jobId }, ct);

    return Results.Accepted($"/jobs/{jobId}", new { jobId, status = "Queued" });
});

jobs.MapGet("/{jobId}", async (string jobId, IJobResultStore results, CancellationToken ct) =>
{
    var attempts = await results.GetAttemptsAsync(jobId, ct);
    return attempts.Count == 0
        ? Results.NotFound(new { jobId, message = "No results yet. The job may still be queued or running." })
        : Results.Ok(new { jobId, status = attempts[^1].Status, attempts });
});

app.Run();

public partial class Program { } // lets the integration tests host the app