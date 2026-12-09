namespace StepRunner.Core;

public class StepValidationException(string message, Exception? inner = null)
    : Exception(message, inner);

public class MissingVariableException(string name)
    : Exception($"No value was provided for variable '{{{{{name}}}}}'.")
{
    public string VariableName { get; } = name;
}

public class AssertionFailedException(string message) : Exception(message);

public class StepFailedException(int stepNumber, Step step, Exception inner)
    : Exception($"Step {stepNumber} ({step.Action} '{step.Selector}') failed: {inner.Message}", inner)
{
    public int StepNumber { get; } = stepNumber;
    public Step Step { get; } = step;
}