using Moq;

namespace StepRunner.Core.Tests;

public class StepRunnerTests
{
    private static readonly RunnerOptions NoDelay = new() { MaxRetries = 2, RetryDelay = TimeSpan.Zero };

    private static Step Click(string selector) => new() { Action = StepAction.Click, Selector = selector };

    [Fact]
    public async Task RunAsync_ExecutesStepsInOrder_WithResolvedVariables()
    {
        var driver = new FakeBrowserDriver();
        var steps = new List<Step>
        {
            new() { Action = StepAction.Fill, Selector = "#carrier", Value = "{{CarrierName}}" },
            new() { Action = StepAction.Select, Selector = "#state", Value = "TX" },
            Click("#submit")
        };

        await new StepRunner(driver, NoDelay).RunAsync(steps,
            new Dictionary<string, string> { ["CarrierName"] = "Acme" });

        Assert.Equal(new[] { "Fill #carrier=Acme", "Select #state=TX", "Click #submit" }, driver.Calls);
    }

    [Fact]
    public async Task RunAsync_RetriesFlakyStep_ThenSucceeds()
    {
        var driver = new FakeBrowserDriver { FailNextCalls = 2 };

        await new StepRunner(driver, NoDelay).RunAsync(new List<Step> { Click("#submit") });

        Assert.Equal(3, driver.Calls.Count); // 2 failures + 1 success
    }

    [Fact]
    public async Task RunAsync_GivesUp_AfterMaxRetries()
    {
        var driver = new FakeBrowserDriver { FailNextCalls = 10 };

        var ex = await Assert.ThrowsAsync<StepFailedException>(
            () => new StepRunner(driver, NoDelay).RunAsync(new List<Step> { Click("#submit") }));

        Assert.Equal(1, ex.StepNumber);
        Assert.IsType<InvalidOperationException>(ex.InnerException);
        Assert.Equal(3, driver.Calls.Count); // 1 try + 2 retries
    }

    [Fact]
    public async Task RunAsync_StopsAtFailingStep_AndReportsItsNumber()
    {
        var driver = new FakeBrowserDriver();
        driver.BrokenSelectors.Add("#missing");
        var steps = new List<Step> { Click("#ok"), Click("#missing"), Click("#never") };

        var ex = await Assert.ThrowsAsync<StepFailedException>(
            () => new StepRunner(driver, NoDelay).RunAsync(steps));

        Assert.Equal(2, ex.StepNumber);
        Assert.DoesNotContain("Click #never", driver.Calls);
    }

    [Fact]
    public async Task RunAsync_DoesNotRetry_FailedAssertion()
    {
        var driver = new FakeBrowserDriver();
        driver.PageText["#status"] = "Pending";
        var steps = new List<Step>
        {
            new() { Action = StepAction.AssertText, Selector = "#status", Value = "Approved" }
        };

        var ex = await Assert.ThrowsAsync<StepFailedException>(
            () => new StepRunner(driver, NoDelay).RunAsync(steps));

        Assert.IsType<AssertionFailedException>(ex.InnerException);
        Assert.Single(driver.Calls); // no retries
    }

    [Fact]
    public async Task RunAsync_AssertText_Passes_WhenTextMatches()
    {
        var driver = new FakeBrowserDriver();
        driver.PageText["#status"] = "Permit Approved";
        var steps = new List<Step>
        {
            new() { Action = StepAction.AssertText, Selector = "#status", Value = "Approved" }
        };

        await new StepRunner(driver, NoDelay).RunAsync(steps);
    }

    [Fact]
    public async Task RunAsync_UsesStepTimeout_OrDefault()
    {
        var driver = new FakeBrowserDriver();
        var options = NoDelay with { DefaultTimeout = TimeSpan.FromSeconds(10) };
        var steps = new List<Step>
        {
            new() { Action = StepAction.WaitFor, Selector = "#a", TimeoutMs = 500 },
            new() { Action = StepAction.WaitFor, Selector = "#b" }
        };

        await new StepRunner(driver, options).RunAsync(steps);

        Assert.Equal(new[] { "WaitFor #a 500ms", "WaitFor #b 10000ms" }, driver.Calls);
    }

    [Fact]
    public async Task RunAsync_ThrowsMissingVariable_BeforeTouchingBrowser()
    {
        var driver = new FakeBrowserDriver();
        var steps = new List<Step>
        {
            new() { Action = StepAction.Fill, Selector = "#x", Value = "{{Unknown}}" }
        };

        await Assert.ThrowsAsync<MissingVariableException>(
            () => new StepRunner(driver, NoDelay).RunAsync(steps));

        Assert.Empty(driver.Calls);
    }

    [Fact]
    public async Task RunAsync_CallsDriverOnce_WithResolvedSelector() // Moq example
    {
        var mock = new Mock<IBrowserDriver>();
        var steps = new List<Step> { Click("#row-{{Id}}") };

        await new StepRunner(mock.Object, NoDelay).RunAsync(steps,
            new Dictionary<string, string> { ["Id"] = "42" });

        mock.Verify(d => d.ClickAsync("#row-42", It.IsAny<CancellationToken>()), Times.Once);
        mock.VerifyNoOtherCalls();
    }
}