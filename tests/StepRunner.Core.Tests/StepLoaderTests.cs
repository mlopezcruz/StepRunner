namespace StepRunner.Core.Tests;

public class StepLoaderTests
{
    [Fact]
    public void FromJson_ParsesValidSteps()
    {
        const string json = """
        [
          { "action": "Fill", "selector": "#name", "value": "{{CarrierName}}" },
          { "action": "click", "selector": "#submit" },
          // comments and trailing commas are allowed
          { "action": "WaitFor", "selector": "#result", "timeoutMs": 5000 },
        ]
        """;

        var steps = StepLoader.FromJson(json);

        Assert.Equal(3, steps.Count);
        Assert.Equal(StepAction.Fill, steps[0].Action);
        Assert.Equal(StepAction.Click, steps[1].Action); // action names are case-insensitive
        Assert.Equal(5000, steps[2].TimeoutMs);
    }

    [Theory]
    [InlineData("not json", "not valid")]
    [InlineData("[]", "no steps")]
    [InlineData("""[{ "action": "Click" }]""", "missing a selector")]
    [InlineData("""[{ "action": "Fill", "selector": "#name" }]""", "missing a value")]
    [InlineData("""[{ "action": "Teleport", "selector": "#x" }]""", "not valid")]
    [InlineData("""[{ "action": "WaitFor", "selector": "#x", "timeoutMs": 0 }]""", "invalid timeout")]
    public void FromJson_RejectsInvalidFiles(string json, string expectedMessage)
    {
        var ex = Assert.Throws<StepValidationException>(() => StepLoader.FromJson(json));
        Assert.Contains(expectedMessage, ex.Message);
    }
}