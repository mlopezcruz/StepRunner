using System.Text.RegularExpressions;

namespace StepRunner.Api;

/// The API's request contract. Serialized onto the queue in the shape the worker reads.
public sealed record SubmitJobRequest
{
    public string? JobId { get; init; }
    public string StepsFile { get; init; } = "permit-steps.json";
    public string StartPage { get; init; } = "permit-form.html";
    public string? CredentialSecret { get; init; }
    public Dictionary<string, string> Variables { get; init; } = new();

    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        if (JobId is not null && !Regex.IsMatch(JobId, "^[a-zA-Z0-9-]{1,40}$"))
            errors["jobId"] = ["Use 1-40 letters, digits or dashes."];

        // Reject paths like "../secrets.json": file names only
        if (StepsFile != Path.GetFileName(StepsFile) || !StepsFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            errors["stepsFile"] = ["Must be a .json file name with no folders."];

        if (StartPage != Path.GetFileName(StartPage))
            errors["startPage"] = ["Must be a file name with no folders."];

        return errors;
    }
}

public sealed record JobAttempt(int Attempt, string Status, long DurationMs, string Error, DateTimeOffset? Timestamp);