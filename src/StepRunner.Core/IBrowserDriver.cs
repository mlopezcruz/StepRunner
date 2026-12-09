namespace StepRunner.Core;

public interface IBrowserDriver
{
    Task FillAsync(string selector, string value, CancellationToken ct = default);
    Task ClickAsync(string selector, CancellationToken ct = default);
    Task SelectAsync(string selector, string value, CancellationToken ct = default);
    Task WaitForAsync(string selector, TimeSpan timeout, CancellationToken ct = default);
    Task<string> GetTextAsync(string selector, CancellationToken ct = default);
}