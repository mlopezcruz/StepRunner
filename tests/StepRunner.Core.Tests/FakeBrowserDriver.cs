namespace StepRunner.Core.Tests;

/// Records every call and can simulate flaky or broken elements.
public sealed class FakeBrowserDriver : IBrowserDriver
{
    public List<string> Calls { get; } = new();
    public Dictionary<string, string> PageText { get; } = new();
    public HashSet<string> BrokenSelectors { get; } = new();
    public int FailNextCalls { get; set; }

    private Task Record(string selector, string call)
    {
        Calls.Add(call);
        if (BrokenSelectors.Contains(selector))
            throw new InvalidOperationException($"Element {selector} not found");
        if (FailNextCalls > 0)
        {
            FailNextCalls--;
            throw new InvalidOperationException("Simulated flaky element");
        }
        return Task.CompletedTask;
    }

    public Task FillAsync(string selector, string value, CancellationToken ct = default)
        => Record(selector, $"Fill {selector}={value}");

    public Task ClickAsync(string selector, CancellationToken ct = default)
        => Record(selector, $"Click {selector}");

    public Task SelectAsync(string selector, string value, CancellationToken ct = default)
        => Record(selector, $"Select {selector}={value}");

    public Task WaitForAsync(string selector, TimeSpan timeout, CancellationToken ct = default)
        => Record(selector, $"WaitFor {selector} {timeout.TotalMilliseconds}ms");

    public async Task<string> GetTextAsync(string selector, CancellationToken ct = default)
    {
        await Record(selector, $"GetText {selector}");
        return PageText.GetValueOrDefault(selector, "");
    }
}