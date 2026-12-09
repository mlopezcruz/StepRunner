using System.Text.Json;
using StepRunner.Core;
using StepRunner.Playwright;
using Runner = StepRunner.Core.StepRunner;

// Used once while building the container image to install Chromium and its Linux dependencies
if (args.Length > 0 && args[0] == "install-browsers")
    return Microsoft.Playwright.Program.Main(["install", "--with-deps", "chromium"]);

string siteDir = Path.Combine(AppContext.BaseDirectory, "testsite");

// Settings come from environment variables so the cloud can pass them in later
string stepsFile = Environment.GetEnvironmentVariable("STEPS_FILE")
    ?? Path.Combine(siteDir, "permit-steps.json");
string startUrl = Environment.GetEnvironmentVariable("START_URL")
    ?? new Uri(Path.Combine(siteDir, "permit-form.html")).AbsoluteUri;
string variablesJson = Environment.GetEnvironmentVariable("VARIABLES")
    ?? """{ "CarrierName": "Acme Hauling", "State": "TX", "PermitType": "Oversize" }""";

var variables = JsonSerializer.Deserialize<Dictionary<string, string>>(variablesJson)!;

Console.WriteLine($"Running {Path.GetFileName(stepsFile)} against {startUrl}");

await using var driver = await PlaywrightDriver.LaunchAsync();
try
{
    await driver.Page.GotoAsync(startUrl);
    var steps = StepLoader.FromFile(stepsFile);
    await new Runner(driver).RunAsync(steps, variables);

    Console.WriteLine($"SUCCESS: {steps.Count} steps completed");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"FAILED: {ex.Message}");
    return 1;
}