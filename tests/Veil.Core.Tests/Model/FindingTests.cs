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
    public void ToString_FindingWithContext_DoesNotContainTheContextText()
    {
        var finding = CreateFinding() with
        {
            Evidence = FindingEvidence.Format | FindingEvidence.ContextKeyword,
            Context = new FindingContext("Khách Nguyễn Thu Hà gọi", "rồi nghỉ", CutBefore: true),
        };

        var text = finding.ToString();

        Assert.DoesNotContain("Nguyễn", text, StringComparison.Ordinal);
        Assert.DoesNotContain("nghỉ", text, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeValue, text, StringComparison.Ordinal);
        Assert.Contains("Evidence = Format, ContextKeyword", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_FindingContext_ShowsLengthsAndFlagsOnly()
    {
        var text = new FindingContext("Nguyễn Thu Hà", "xong", CutAfter: true).ToString();

        Assert.DoesNotContain("Nguyễn", text, StringComparison.Ordinal);
        Assert.DoesNotContain("xong", text, StringComparison.Ordinal);
        Assert.Contains("Before = ***(13)", text, StringComparison.Ordinal);
        Assert.Contains("After = ***(4)", text, StringComparison.Ordinal);
        Assert.Contains("CutAfter = True", text, StringComparison.Ordinal);
    }

    [Fact]
    public void New_PositionalConstructorOnly_HasNoEvidenceAndNoContext()
    {
        var finding = CreateFinding();

        Assert.Equal(FindingEvidence.None, finding.Evidence);
        Assert.Null(finding.Context);
    }

    [Fact]
    public void Equals_DifferentEvidenceOrContext_ReturnsFalse()
    {
        // Evidence and context are data of the finding; exports never compare findings with Equals (they use the place).
        Assert.NotEqual(CreateFinding(), CreateFinding() with { Evidence = FindingEvidence.Format });
        Assert.NotEqual(CreateFinding(), CreateFinding() with { Context = new FindingContext("a", "b") });
        Assert.Equal(
            CreateFinding() with { Context = new FindingContext("a", "b") },
            CreateFinding() with { Context = new FindingContext("a", "b") });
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
