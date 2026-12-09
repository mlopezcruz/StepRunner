using System.Diagnostics;
using System.Text.Json;
using Azure.Core;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;
using StepRunner.Core;
using StepRunner.Playwright;
using Runner = StepRunner.Core.StepRunner;
using Azure;
using Azure.Security.KeyVault.Secrets;

// Used once while building the container image
if (args is ["install-browsers"])
    return Microsoft.Playwright.Program.Main(["install", "--with-deps", "chromium"]);

string siteDir = Path.Combine(AppContext.BaseDirectory, "testsite");
string? queueUrl = Environment.GetEnvironmentVariable("QUEUE_URL");

// Local/demo mode: no queue configured, run the sample job
if (queueUrl is null)
{
    var demo = new JobRequest
    {
        JobId = "local-demo",
        Variables = new() { ["CarrierName"] = "Acme Hauling", ["State"] = "TX", ["PermitType"] = "Oversize" }
    };
    return (await RunJobAsync(demo, siteDir)).Succeeded ? 0 : 1;
}

// In Azure: the job's managed identity. Locally: your `az login`.
string? clientId = Environment.GetEnvironmentVariable("AZURE_CLIENT_ID");
TokenCredential credential = clientId is not null
    ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
    : new AzureCliCredential();

var queue = new QueueClient(new Uri(queueUrl), credential);
var poison = new QueueClient(new Uri(queueUrl + "-poison"), credential);

// Result storage is optional: skipped if not configured
string? tracesUrl = Environment.GetEnvironmentVariable("TRACES_CONTAINER_URL");
string? tableUrl = Environment.GetEnvironmentVariable("RESULTS_TABLE_URL");
var traces = tracesUrl is null ? null : new BlobContainerClient(new Uri(tracesUrl), credential);
var results = tableUrl is null ? null : new TableClient(new Uri(tableUrl), "jobresults", credential);
string? vaultUrl = Environment.GetEnvironmentVariable("KEY_VAULT_URL");
var secrets = vaultUrl is null ? null : new SecretClient(new Uri(vaultUrl), credential);

// Hide the message for 10 minutes while we work on it
var message = (await queue.ReceiveMessageAsync(visibilityTimeout: TimeSpan.FromMinutes(10))).Value;
if (message is null)
{
    Console.WriteLine("Queue is empty, nothing to do.");
    return 0;
}

JobRequest? job = null;
try
{
    job = JsonSerializer.Deserialize<JobRequest>(message.MessageText,
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
}
catch (JsonException) { }

if (job is null)
{
    Console.Error.WriteLine("Invalid job message; moved to poison queue.");
    await poison.SendMessageAsync(message.MessageText);
    await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt);
    return 1;
}

JobResult result;
try
{
    job = await WithCredentialsAsync(job, secrets);
    result = await RunJobAsync(job, siteDir);
}
catch (Exception ex) when (ex is RequestFailedException or InvalidOperationException or JsonException)
{
   string reason = ex is RequestFailedException rfe ? $"{rfe.Status} {rfe.ErrorCode}" : ex.Message;
    Console.Error.WriteLine($"[{job.JobId}] FAILED: could not load credentials: {reason}");
    result = new JobResult(false, 0, $"Credential error: {reason}", null);
}

// Upload the Playwright trace for failed runs
string traceBlob = "";
if (result.TraceFile is not null && traces is not null)
{
    traceBlob = $"{job.JobId}/attempt-{message.DequeueCount}.zip";
    await using (var file = File.OpenRead(result.TraceFile))
        await traces.UploadBlobAsync(traceBlob, file);
    Console.WriteLine($"[{job.JobId}] Trace uploaded: {traceBlob}");
}

// Record the outcome: one row per attempt, partitioned by day
if (results is not null)
{
    await results.UpsertEntityAsync(new TableEntity(
        DateTime.UtcNow.ToString("yyyy-MM-dd"), $"{job.JobId}-{message.DequeueCount}")
    {
        ["Status"] = result.Succeeded ? "Succeeded" : "Failed",
        ["Attempt"] = message.DequeueCount,
        ["StepsFile"] = job.StepsFile,
        ["DurationMs"] = result.DurationMs,
        ["Error"] = result.Error ?? "",
        ["TraceBlob"] = traceBlob
    });
}

if (result.Succeeded)
{
    await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt);
}
else if (message.DequeueCount >= 3)
{
    Console.Error.WriteLine($"[{job.JobId}] Failed {message.DequeueCount} times; moved to poison queue.");
    await poison.SendMessageAsync(message.MessageText);
    await queue.DeleteMessageAsync(message.MessageId, message.PopReceipt);
}
// Otherwise leave it: it reappears after the visibility timeout and gets retried

return result.Succeeded ? 0 : 1;

static async Task<JobResult> RunJobAsync(JobRequest job, string siteDir)
{
    // GetFileName blocks paths like "../../secrets.json" in a message
    string stepsPath = Path.Combine(siteDir, Path.GetFileName(job.StepsFile));
	
	string startUrl = job.StartUrl
        ?? new Uri(Path.Combine(siteDir, Path.GetFileName(job.StartPage))).AbsoluteUri;

    Console.WriteLine($"[{job.JobId}] Running {Path.GetFileName(stepsPath)} against {startUrl}");
    var timer = Stopwatch.StartNew();

    await using var driver = await PlaywrightDriver.LaunchAsync();
    try
    {
        await driver.Page.GotoAsync(startUrl);
        var steps = StepLoader.FromFile(stepsPath);
        await new Runner(driver).RunAsync(steps, job.Variables);
        Console.WriteLine($"[{job.JobId}] SUCCESS (v2): {steps.Count} steps completed");
        return new JobResult(true, timer.ElapsedMilliseconds, null, null);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[{job.JobId}] FAILED: {ex.Message}");
        string traceFile = Path.Combine(Path.GetTempPath(), $"{job.JobId}-{Guid.NewGuid():N}.zip");
        await driver.SaveTraceAsync(traceFile);
        return new JobResult(false, timer.ElapsedMilliseconds, ex.Message, traceFile);
    }
}

static async Task<JobRequest> WithCredentialsAsync(JobRequest job, SecretClient? secrets)
{
    if (job.CredentialSecret is null) return job;
    if (secrets is null) throw new InvalidOperationException("KEY_VAULT_URL is not configured.");

    KeyVaultSecret secret = await secrets.GetSecretAsync(job.CredentialSecret);
    var login = JsonSerializer.Deserialize<SiteLogin>(secret.Value,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidOperationException("Credential secret is empty.");

    Console.WriteLine($"[{job.JobId}] Loaded credentials '{job.CredentialSecret}' from Key Vault");

    // Copy so the secret values live only in this job's variables, never in the message
    return job with
    {
        Variables = new Dictionary<string, string>(job.Variables)
        {
            ["Username"] = login.Username,
            ["Password"] = login.Password
        }
    };
}

record JobRequest
{
    public string JobId { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public string StepsFile { get; init; } = "permit-steps.json";
    public string StartPage { get; init; } = "permit-form.html";
    public string? StartUrl { get; init; }
    public string? CredentialSecret { get; init; }
    public Dictionary<string, string> Variables { get; init; } = new();
}

record SiteLogin(string Username, string Password);

record JobResult(bool Succeeded, long DurationMs, string? Error, string? TraceFile);