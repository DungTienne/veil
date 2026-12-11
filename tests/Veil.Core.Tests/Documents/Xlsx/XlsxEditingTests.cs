using Veil.Core.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class XlsxEditingTests
{
    [Theory]
    [InlineData("tran.b@|example.com", 0, 18, "[E]", "[E]|")]
    [InlineData("tran.b@|example.com", 5, 4, "XX", "tran.XX|ample.com")]
    [InlineData("tran.b@|example.com", 8, 3, "X", "tran.b@|eXple.com")]
    [InlineData("tran.b@|example.com", 0, 0, "<", "<tran.b@|example.com")]
    [InlineData("tran.b@|example.com", 7, 0, "<", "tran.b@|<example.com")]
    [InlineData("tran.b@|example.com", 18, 0, ">", "tran.b@|example.com>")]
    [InlineData("tran.b@|example.com", 7, 4, "", "tran.b@|ple.com")]
    [InlineData("ab|cd|ef", 1, 4, "-", "a-||f")]
    [InlineData("ab||ef", 2, 2, "X", "ab||X")]
    public void ApplyToRuns_Edit_PutsTheReplacementInTheFirstTouchedRun(string runs, int start, int length, string replacement, string expected)
    {
        string[] result = TextEdits.ApplyToRuns(runs.Split('|'), [new ResolvedEdit(start, start + length, replacement)]);

        Assert.Equal(expected, string.Join('|', result));
    }

    [Fact]
    public void ApplyToRuns_TwoEditsInDifferentRuns_AreBothApplied()
    {
        string[] result = TextEdits.ApplyToRuns(["call 0912", "345678 or a@b.co"], [new ResolvedEdit(5, 15, "[P]"), new ResolvedEdit(19, 25, "[E]")]);

        Assert.Equal(["call [P]", " or [E]"], result);
    }

    [Fact]
    public void ApplyToRuns_NoRuns_ReturnsNothing()
    {
        Assert.Empty(TextEdits.ApplyToRuns([], [new ResolvedEdit(0, 0, "x")]));
    }

    [Fact]
    public void Apply_WholeText_ReplacesEachRange()
    {
        Assert.Equal("a-c-e", TextEdits.Apply("abcde", [new ResolvedEdit(1, 2, "-"), new ResolvedEdit(3, 4, "-")]));
        Assert.Equal("abcde", TextEdits.Apply("abcde", []));
    }

    [Fact]
    public void Resolve_EditsInAnyOrder_AreSortedAndZeroLengthEditsAtTheSamePlaceKeepTheirOrder()
    {
        var group = new EditGroup();
        group.Add(3, 1, "c");
        group.Add(0, 0, "a");
        group.Add(0, 0, "b");

        ResolvedEdit[] resolved = group.Resolve(10);

        Assert.Equal(["a", "b", "c"], resolved.Select(edit => edit.Replacement));
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, -1)]
    [InlineData(5, 6)]
    [InlineData(11, 0)]
    public void Resolve_EditOutsideTheText_Throws(int start, int length)
    {
        var group = new EditGroup();
        group.Add(start, length, "x");

        Assert.Throws<ArgumentException>(() => group.Resolve(10));
    }

    [Fact]
    public void Resolve_OverlappingEdits_Throws()
    {
        var group = new EditGroup();
        group.Add(0, 5, "x");
        group.Add(4, 2, "y");

        Assert.Throws<ArgumentException>(() => group.Resolve(10));
    }

    [Fact]
    public void Resolve_AdjacentEdits_AreAllowed()
    {
        var group = new EditGroup();
        group.Add(0, 5, "x");
        group.Add(5, 2, "y");

        Assert.Equal(2, group.Resolve(10).Length);
    }

    [Fact]
    public void Splice_ChangesOnlyTheGivenLiteralsAndEscapesQuotes()
    {
        const string formula = "IF(A1=\"a\",\"b \"\"c\"\"\",\"d\")";
        List<FormulaLiteral> literals = FormulaLiterals.Find(formula);

        string result = FormulaLiterals.Splice(formula, [(literals[1], "say \"x\""), (literals[2], "e")]);

        Assert.Equal("IF(A1=\"a\",\"say \"\"x\"\"\",\"e\")", result);
    }

    [Theory]
    [InlineData("mailto:a@b.co", true)]
    [InlineData("MAILTO:a@b.co", true)]
    [InlineData("tel:+84912345678", true)]
    [InlineData("http://example.com", true)]
    [InlineData("https://example.com/x", true)]
    [InlineData("ftp://example.com", false)]
    [InlineData("file:///c:/data.xlsx", false)]
    [InlineData("Sheet2!A1", false)]
    public void IsScanned_Target_OnlyForPersonalDataSchemes(string target, bool expected)
    {
        Assert.Equal(expected, HyperlinkTargets.IsScanned(target));
    }

    [Theory]
    [InlineData("mailto:b@example.com", "mailto:b@example.com")]
    [InlineData("https://example.com/p/[PHONE]", "https://example.com/p/%5BPHONE%5D")]
    [InlineData("https://example.com/p/SĐT 1", "https://example.com/p/S%C4%90T%201")]
    [InlineData("mailto:[EMAIL]", "mailto%3A%5BEMAIL%5D")]
    [InlineData("", "")]
    public void ToUri_EditedTarget_IsAlwaysAValidUri(string text, string expected)
    {
        Uri uri = HyperlinkTargets.ToUri(text);

        Assert.Equal(expected, uri.OriginalString);
    }
}
