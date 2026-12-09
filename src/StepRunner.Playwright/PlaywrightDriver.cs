using Microsoft.Playwright;
using StepRunner.Core;

namespace StepRunner.Playwright;

public sealed class PlaywrightDriver : IBrowserDriver, IAsyncDisposable
{
    private readonly IPlaywright? _playwright;
    private readonly IBrowser? _browser;
    private readonly IBrowserContext? _context;

    public IPage Page { get; }

    public PlaywrightDriver(IPage page) => Page = page;

    private PlaywrightDriver(IPlaywright playwright, IBrowser browser, IBrowserContext context, IPage page)
        : this(page)
    {
        _playwright = playwright;
        _browser = browser;
        _context = context;
    }

    /// Launches Chromium with tracing on, so failures can be replayed step by step.
    public static async Task<PlaywrightDriver> LaunchAsync(bool headless = true, int defaultTimeoutMs = 10_000)
    {
        // Fully qualified: "Playwright" alone would mean this project's namespace
        var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        var browser = await playwright.Chromium.LaunchAsync(new() { Headless = headless });
        var context = await browser.NewContextAsync();
        await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });

        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(defaultTimeoutMs);

        return new PlaywrightDriver(playwright, browser, context, page);
    }

    public Task FillAsync(string selector, string value, CancellationToken ct = default)
        => Page.Locator(selector).FillAsync(value);

    public Task ClickAsync(string selector, CancellationToken ct = default)
        => Page.Locator(selector).ClickAsync();

    public async Task SelectAsync(string selector, string value, CancellationToken ct = default)
        => await Page.Locator(selector).SelectOptionAsync(value);

    public Task WaitForAsync(string selector, TimeSpan timeout, CancellationToken ct = default)
        => Page.Locator(selector).WaitForAsync(new()
        {
            State = WaitForSelectorState.Visible,
            Timeout = (float)timeout.TotalMilliseconds
        });

    public Task<string> GetTextAsync(string selector, CancellationToken ct = default)
        => Page.Locator(selector).InnerTextAsync();

    public async Task SaveTraceAsync(string path)
    {
        if (_context is not null)
            await _context.Tracing.StopAsync(new() { Path = path });
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null) await _browser.CloseAsync();
        _playwright?.Dispose();
    }
}