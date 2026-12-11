using Veil.Core.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class FormulaLiteralsTests
{
    [Theory]
    [InlineData("A1+B1")]
    [InlineData("")]
    [InlineData("SUM(Table1[[#This Row],[say \"x\"]])")]
    [InlineData("'Sheet \"Q\"'!A1")]
    [InlineData("'It''s \"q\"'!A1+[1]Sheet1!B2")]
    [InlineData("\"unterminated")]
    public void Find_NoLiteral_ReturnsEmpty(string formula)
    {
        Assert.Empty(FormulaLiterals.Find(formula));
    }

    [Fact]
    public void Find_SeveralLiterals_ReturnsTextAndPositionsInOrder()
    {
        const string formula = "IF(A1=\"yes\",\"no\",\"\")&\"x\"";

        var literals = FormulaLiterals.Find(formula);

        Assert.Equal(["yes", "no", string.Empty, "x"], literals.Select(literal => literal.Text));
        Assert.All(literals, literal => Assert.Equal(literal.Text, formula.Substring(literal.Start, literal.Length)));
    }

    [Fact]
    public void Find_DoubledQuotes_UnescapesTextAndKeepsEscapedLength()
    {
        const string formula = "\"say \"\"hi\"\"\"&B1";

        FormulaLiteral literal = Assert.Single(FormulaLiterals.Find(formula));

        Assert.Equal("say \"hi\"", literal.Text);
        Assert.Equal("say \"\"hi\"\"", formula.Substring(literal.Start, literal.Length));
    }

    [Fact]
    public void Find_LiteralAfterSheetNameWithQuotes_IsStillFound()
    {
        var literals = FormulaLiterals.Find("'My \"Sheet\"'!A1&\"after\"");

        Assert.Equal(["after"], literals.Select(literal => literal.Text));
    }

    [Fact]
    public void FindInto_ExistingList_AppendsWithoutClearing()
    {
        var list = new List<FormulaLiteral> { new(0, 0, "old") };

        FormulaLiterals.FindInto("\"new\"", list);

        Assert.Equal(["old", "new"], list.Select(literal => literal.Text));
    }

    [Fact]
    public void Escape_Quotes_DoublesThem()
    {
        Assert.Equal("say \"\"hi\"\"", FormulaLiterals.Escape("say \"hi\""));
        Assert.Equal("plain", FormulaLiterals.Escape("plain"));
    }

    [Theory]
    [InlineData("\"a,b,c\"", "a,b,c")]
    [InlineData("  \"a,b\"  ", "a,b")]
    [InlineData("\"say \"\"hi\"\"\"", "say \"hi\"")]
    public void TryGetWholeLiteral_OnlyALiteral_ReturnsIt(string formula, string expected)
    {
        Assert.True(FormulaLiterals.TryGetWholeLiteral(formula, out FormulaLiteral literal));
        Assert.Equal(expected, literal.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("$A$1:$A$3")]
    [InlineData("\"a\"&\"b\"")]
    [InlineData("\"a\"&B1")]
    [InlineData("\"")]
    public void TryGetWholeLiteral_AnythingElse_ReturnsFalse(string? formula)
    {
        Assert.False(FormulaLiterals.TryGetWholeLiteral(formula, out _));
    }
}
