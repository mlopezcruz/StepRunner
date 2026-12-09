using Polly;
using Polly.Retry;

namespace StepRunner.Core;

public sealed record RunnerOptions
{
    public int MaxRetries { get; init; } = 2;
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan DefaultTimeout { get; init; } = TimeSpan.FromSeconds(10);
}

public sealed class StepRunner
{
    private readonly IBrowserDriver _driver;
    private readonly RunnerOptions _options;
    private readonly ResiliencePipeline _retry;

    public StepRunner(IBrowserDriver driver, RunnerOptions? options = null)
    {
        _driver = driver;
        _options = options ?? new RunnerOptions();

        _retry = _options.MaxRetries > 0
            ? new ResiliencePipelineBuilder()
                .AddRetry(new RetryStrategyOptions
                {
                    MaxRetryAttempts = _options.MaxRetries,
                    Delay = _options.RetryDelay,
                    BackoffType = DelayBackoffType.Constant,
                    // Retry flaky browser errors, but not failed assertions or cancellation
                    ShouldHandle = args => ValueTask.FromResult(
                        args.Outcome.Exception is { } ex
                        && ex is not (AssertionFailedException or OperationCanceledException))
                })
                .Build()
            : ResiliencePipeline.Empty;
    }

    public async Task RunAsync(
        IReadOnlyList<Step> steps,
        IReadOnlyDictionary<string, string>? variables = null,
        CancellationToken ct = default)
    {
        variables ??= new Dictionary<string, string>();

        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var selector = TemplateResolver.Resolve(step.Selector, variables)!;
            var value = TemplateResolver.Resolve(step.Value, variables);

            try
            {
                await _retry.ExecuteAsync(
                    token => new ValueTask(ExecuteStepAsync(step, selector, value, token)), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new StepFailedException(i + 1, step, ex);
            }
        }
    }

    private async Task ExecuteStepAsync(Step step, string selector, string? value, CancellationToken ct)
    {
        switch (step.Action)
        {
            case StepAction.Fill:
                await _driver.FillAsync(selector, value!, ct);
                break;
            case StepAction.Click:
                await _driver.ClickAsync(selector, ct);
                break;
            case StepAction.Select:
                await _driver.SelectAsync(selector, value!, ct);
                break;
            case StepAction.WaitFor:
                var timeout = step.TimeoutMs is int ms ? TimeSpan.FromMilliseconds(ms) : _options.DefaultTimeout;
                await _driver.WaitForAsync(selector, timeout, ct);
                break;
            case StepAction.AssertText:
                var actual = await _driver.GetTextAsync(selector, ct);
                if (!actual.Contains(value!, StringComparison.Ordinal))
                    throw new AssertionFailedException(
                        $"Expected '{selector}' to contain \"{value}\" but found \"{actual}\".");
                break;
            default:
                throw new StepValidationException($"Unsupported action '{step.Action}'.");
        }
    }
}