using System.Text.RegularExpressions;

namespace StepRunner.Core;

public static partial class TemplateResolver
{
    [GeneratedRegex(@"\{\{\s*(\w+)\s*\}\}")]
    private static partial Regex Placeholder();

    public static string? Resolve(string? text, IReadOnlyDictionary<string, string> variables)
    {
        if (text is null) return null;

        return Placeholder().Replace(text, m =>
        {
            var name = m.Groups[1].Value;
            return variables.TryGetValue(name, out var value)
                ? value
                : throw new MissingVariableException(name);
        });
    }
}