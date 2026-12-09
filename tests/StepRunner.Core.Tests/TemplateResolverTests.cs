namespace StepRunner.Core.Tests;

public class TemplateResolverTests
{
    private static readonly Dictionary<string, string> Vars = new()
    {
        ["CarrierName"] = "Acme Hauling",
        ["State"] = "TX"
    };

    [Theory]
    [InlineData("{{CarrierName}}", "Acme Hauling")]
    [InlineData("Carrier: {{ CarrierName }}", "Carrier: Acme Hauling")]
    [InlineData("{{CarrierName}} ({{State}})", "Acme Hauling (TX)")]
    [InlineData("no variables here", "no variables here")]
    public void Resolve_ReplacesPlaceholders(string input, string expected)
        => Assert.Equal(expected, TemplateResolver.Resolve(input, Vars));

    [Fact]
    public void Resolve_ReturnsNull_ForNullInput()
        => Assert.Null(TemplateResolver.Resolve(null, Vars));

    [Fact]
    public void Resolve_Throws_WhenVariableMissing()
    {
        var ex = Assert.Throws<MissingVariableException>(
            () => TemplateResolver.Resolve("{{PermitNumber}}", Vars));
        Assert.Equal("PermitNumber", ex.VariableName);
    }
}