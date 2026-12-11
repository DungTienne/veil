using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Model;

public sealed class FindingTests
{
    private const string FakeValue = "0912345678";

    private static Finding CreateFinding(string value = FakeValue) =>
        new(new TextLocation("doc", 2), 5, value.Length, FindingKind.Phone, value, Confidence.High, "builtin.phone");

    [Fact]
    public void ToString_Finding_DoesNotContainValue()
    {
        var text = CreateFinding().ToString();

        Assert.DoesNotContain(FakeValue, text, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_Finding_ShowsMaskAndLength()
    {
        var text = CreateFinding().ToString();

        Assert.Contains("***(10)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_Finding_ShowsOtherMembers()
    {
        var text = CreateFinding().ToString();

        Assert.Contains("Kind = Phone", text, StringComparison.Ordinal);
        Assert.Contains("Start = 5", text, StringComparison.Ordinal);
        Assert.Contains("RuleId = builtin.phone", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Equals_SameValues_ReturnsTrue()
    {
        Assert.Equal(CreateFinding(), CreateFinding());
    }

    [Fact]
    public void Equals_DifferentValue_ReturnsFalse()
    {
        Assert.NotEqual(CreateFinding(), CreateFinding("0987654321"));
    }
}
