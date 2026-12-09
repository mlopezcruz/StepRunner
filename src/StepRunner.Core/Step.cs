namespace StepRunner.Core;

public enum StepAction { Fill, Click, Select, WaitFor, AssertText }

public sealed record Step
{
    public StepAction Action { get; init; }
    public string? Selector { get; init; }
    public string? Value { get; init; }
    public int? TimeoutMs { get; init; }
    public string? Description { get; init; }
}