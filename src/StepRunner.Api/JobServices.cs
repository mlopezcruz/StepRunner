using System.Text.Json;
using Azure.Data.Tables;
using Azure.Storage.Queues;

namespace StepRunner.Api;

public interface IJobQueue
{
    Task EnqueueAsync(SubmitJobRequest job, CancellationToken ct);
}

public interface IJobResultStore
{
    Task<IReadOnlyList<JobAttempt>> GetAttemptsAsync(string jobId, CancellationToken ct);
}

public sealed class AzureJobQueue(QueueClient queue) : IJobQueue
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task EnqueueAsync(SubmitJobRequest job, CancellationToken ct) =>
        queue.SendMessageAsync(JsonSerializer.Serialize(job, Json), ct);
}

public sealed class TableJobResultStore(TableClient table) : IJobResultStore
{
    public async Task<IReadOnlyList<JobAttempt>> GetAttemptsAsync(string jobId, CancellationToken ct)
    {
        // Row keys are "{jobId}-{attempt}", so a range query finds every attempt on any day
        string filter = TableClient.CreateQueryFilter($"RowKey ge {jobId + "-"} and RowKey lt {jobId + "-~"}");

        var attempts = new List<JobAttempt>();
        await foreach (var e in table.QueryAsync<TableEntity>(filter, cancellationToken: ct))
        {
            attempts.Add(new JobAttempt(
                (int)(e.GetInt64("Attempt") ?? 0),
                e.GetString("Status") ?? "Unknown",
                e.GetInt64("DurationMs") ?? 0,
                e.GetString("Error") ?? "",
                e.Timestamp));
        }
        return attempts.OrderBy(a => a.Attempt).ToList();
    }
}