using System.Text.Json;
using Azure.Identity;
using Azure.Storage.Queues;
using StepRunner.Core;
using StepRunner.Playwright;
using Runner = StepRunner.Core.StepRunner;
using Azure.Core;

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
    return await RunJobAsync(demo, siteDir) ? 0 : 1;
}

// Queue mode: managed identity in Azure, your az login locally. No connection strings.
// In Azure, AZURE_CLIENT_ID is set and we use the job's managed identity.
// Locally it isn't, so we use your `az login`. Explicit beats guessing.
string? clientId = Environment.GetEnvironmentVariable("AZURE_CLIENT_ID");
TokenCredential credential = clientId is not null
    ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
    : new AzureCliCredential();
	
var queue = new QueueClient(new Uri(queueUrl), credential);
var poison = new QueueClient(new Uri(queueUrl + "-poison"), credential);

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

bool succeeded = await RunJobAsync(job, siteDir);

if (succeeded)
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

return succeeded ? 0 : 1;

static async Task<bool> RunJobAsync(JobRequest job, string siteDir)
{
    // GetFileName blocks paths like "../../secrets.json" in a message
    string stepsPath = Path.Combine(siteDir, Path.GetFileName(job.StepsFile));
    string startUrl = job.StartUrl ?? new Uri(Path.Combine(siteDir, "permit-form.html")).AbsoluteUri;

    Console.WriteLine($"[{job.JobId}] Running {Path.GetFileName(stepsPath)} against {startUrl}");

    await using var driver = await PlaywrightDriver.LaunchAsync();
    try
    {
        await driver.Page.GotoAsync(startUrl);
        var steps = StepLoader.FromFile(stepsPath);
        await new Runner(driver).RunAsync(steps, job.Variables);
        Console.WriteLine($"[{job.JobId}] SUCCESS: {steps.Count} steps completed");
        return true;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[{job.JobId}] FAILED: {ex.Message}");
        return false;
    }
}

record JobRequest
{
    public string JobId { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public string StepsFile { get; init; } = "permit-steps.json";
    public string? StartUrl { get; init; }
    public Dictionary<string, string> Variables { get; init; } = new();
}