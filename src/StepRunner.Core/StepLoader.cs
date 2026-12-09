using System.Text.Json;
using System.Text.Json.Serialization;

namespace StepRunner.Core;

public static class StepLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IReadOnlyList<Step> FromFile(string path) => FromJson(File.ReadAllText(path));

    public static IReadOnlyList<Step> FromJson(string json)
    {
        List<Step>? steps;
        try
        {
            steps = JsonSerializer.Deserialize<List<Step>>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new StepValidationException($"Step file is not valid: {ex.Message}", ex);
        }

        if (steps is null || steps.Count == 0)
            throw new StepValidationException("Step file contains no steps.");

        Validate(steps);
        return steps;
    }

    public static void Validate(IReadOnlyList<Step> steps)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            int n = i + 1;

            if (string.IsNullOrWhiteSpace(step.Selector))
                throw new StepValidationException($"Step {n} ({step.Action}) is missing a selector.");

            bool needsValue = step.Action is StepAction.Fill or StepAction.Select or StepAction.AssertText;
            if (needsValue && step.Value is null)
                throw new StepValidationException($"Step {n} ({step.Action}) is missing a value.");

            if (step.TimeoutMs is <= 0)
                throw new StepValidationException($"Step {n} has an invalid timeout.");
        }
    }
}