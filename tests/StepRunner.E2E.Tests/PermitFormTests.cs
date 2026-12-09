using StepRunner.Core;
using StepRunner.Playwright;
using Runner = StepRunner.Core.StepRunner; // avoids clash with the StepRunner namespace

namespace StepRunner.E2E.Tests;

public class PermitFormTests
{
    private static string SiteFile(string name) => Path.Combine(AppContext.BaseDirectory, "testsite", name);
    private static string FormUrl => new Uri(SiteFile("permit-form.html")).AbsoluteUri;

    /// Runs a test and saves a Playwright trace if it fails.
    private static async Task RunWithTraceAsync(string testName, Func<PlaywrightDriver, Task> test, int timeoutMs = 10_000)
    {
        await using var driver = await PlaywrightDriver.LaunchAsync(defaultTimeoutMs: timeoutMs);
        try
        {
            await test(driver);
        }
        catch
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "traces");
            Directory.CreateDirectory(dir);
            await driver.SaveTraceAsync(Path.Combine(dir, $"{testName}.zip"));
            throw;
        }
    }

    [Fact]
    public Task PermitOrder_Succeeds_WithValidData() =>
        RunWithTraceAsync(nameof(PermitOrder_Succeeds_WithValidData), async driver =>
        {
            await driver.Page.GotoAsync(FormUrl);
            var steps = StepLoader.FromFile(SiteFile("permit-steps.json"));
            var variables = new Dictionary<string, string>
            {
                ["CarrierName"] = "Acme Hauling",
                ["State"] = "TX",
                ["PermitType"] = "Oversize"
            };

            await new Runner(driver).RunAsync(steps, variables);
        });

    [Fact]
    public Task PermitOrder_ReportsFailingStep_WhenElementIsMissing() =>
        RunWithTraceAsync(nameof(PermitOrder_ReportsFailingStep_WhenElementIsMissing), async driver =>
        {
            await driver.Page.GotoAsync(FormUrl);
            var steps = new List<Step>
            {
                new() { Action = StepAction.Fill, Selector = "#carrier", Value = "Acme" },
                new() { Action = StepAction.Click, Selector = "#does-not-exist" }
            };
            var options = new RunnerOptions { MaxRetries = 1, RetryDelay = TimeSpan.Zero };

            var ex = await Assert.ThrowsAsync<StepFailedException>(
                () => new Runner(driver, options).RunAsync(steps));

            Assert.Equal(2, ex.StepNumber);
        }, timeoutMs: 2_000);
}