using Veil.Core.Documents.PlainText;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents;

public sealed class PlainTextDocumentTests
{
    private sealed record OtherLocation(string DocumentId) : Location(DocumentId);

    private static TextEdit Edit(int line, int start, int length, string replacement) =>
        new(new TextLocation("text", line), start, length, replacement);

    [Theory]
    [InlineData("", 0, "")]
    [InlineData("a", 1, "a")]
    [InlineData("a\nb", 2, "a|b")]
    [InlineData("a\r\nb", 2, "a|b")]
    [InlineData("a\rb", 2, "a|b")]
    [InlineData("a\n\nb", 3, "a||b")]
    [InlineData("a\r\n\r\nb", 3, "a||b")]
    [InlineData("a\n", 1, "a")]
    [InlineData("a\r\n", 1, "a")]
    [InlineData("\r\n", 1, "")]
    [InlineData("\n\r", 2, "|")]
    [InlineData("a\r\nb\nc\rd", 4, "a|b|c|d")]
    public void Lines_Text_SplitsAtEveryKindOfLineBreak(string text, int expectedCount, string expectedJoined)
    {
        var lines = PlainTextDocument.Lines(text);

        Assert.Equal(expectedCount, lines.Count);
        Assert.Equal(expectedJoined, string.Join('|', lines.Select(line => text.Substring(line.Start, line.Length))));
        Assert.Equal(Enumerable.Range(0, expectedCount), lines.Select(line => line.Index));
    }

    [Fact]
    public void Lines_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => PlainTextDocument.Lines(null!));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void Apply_MultipleLines_KeepsOriginalLineBreaks(string lineBreak)
    {
        string text = string.Join(lineBreak, "call 111", "", "mail 222");

        string result = PlainTextDocument.Apply(text, [Edit(0, 5, 3, "[A]"), Edit(2, 5, 3, "[B]")], spans: null);

        Assert.Equal(string.Join(lineBreak, "call [A]", "", "mail [B]"), result);
    }

    [Fact]
    public void Apply_NoEdits_ReturnsTheSameText()
    {
        Assert.Equal("a\r\nb", PlainTextDocument.Apply("a\r\nb", [], spans: null));
    }

    [Fact]
    public void Apply_EditsInAnyOrder_AreAppliedByPosition()
    {
        var spans = new List<OutputSpan>();

        string result = PlainTextDocument.Apply("abc\ndef", [Edit(1, 0, 1, "XX"), Edit(0, 2, 1, "Y"), Edit(0, 0, 1, "Z")], spans);

        Assert.Equal("ZbY\nXXef", result);
        Assert.Equal([2, 1, 0], spans.Select(span => span.EditIndex));
    }

    [Fact]
    public void Apply_Spans_PointAtTheReplacementsInTheNewText()
    {
        var spans = new List<OutputSpan>();

        string result = PlainTextDocument.Apply("tel 0912345678 and 0987654321\nend", [Edit(0, 4, 10, "[SĐT_001]"), Edit(0, 19, 10, "")], spans);

        Assert.Equal("tel [SĐT_001] and \nend", result);
        Assert.Collection(
            spans,
            first =>
            {
                Assert.Equal(new OutputSpan(0, 4, 9), first);
                Assert.Equal("[SĐT_001]", result.Substring(first.Start, first.Length));
            },
            second => Assert.Equal(new OutputSpan(1, 18, 0), second));
    }

    [Fact]
    public void Apply_AdjacentEdits_AreAllowed()
    {
        string result = PlainTextDocument.Apply("abcd", [Edit(0, 0, 2, "1"), Edit(0, 2, 2, "2")], spans: null);

        Assert.Equal("12", result);
    }

    [Fact]
    public void Apply_OverlappingEdits_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => PlainTextDocument.Apply("abcdef", [Edit(0, 0, 4, "x"), Edit(0, 3, 2, "y")], spans: null));
    }

    [Fact]
    public void Apply_SameEditTwice_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => PlainTextDocument.Apply("abcdef", [Edit(0, 1, 2, "x"), Edit(0, 1, 2, "x")], spans: null));
    }

    [Theory]
    [InlineData(0, 2, 2)]
    [InlineData(0, -1, 1)]
    [InlineData(0, 0, -1)]
    [InlineData(0, 4, 0)]
    [InlineData(0, 0, int.MaxValue)]
    [InlineData(1, 0, 2)]
    [InlineData(2, 0, 0)]
    [InlineData(-1, 0, 0)]
    public void Apply_EditOutsideItsLine_ThrowsArgumentException(int line, int start, int length)
    {
        // Line 0 is "abc": an edit may not reach into the line break or the next line.
        Assert.Throws<ArgumentException>(() => PlainTextDocument.Apply("abc\nd", [Edit(line, start, length, "x")], spans: null));
    }

    [Fact]
    public void Apply_EditNotOnATextLine_ThrowsArgumentException()
    {
        var edit = new TextEdit(new OtherLocation("text"), 0, 1, "x");

        Assert.Throws<ArgumentException>(() => PlainTextDocument.Apply("abc", [edit], spans: null));
    }

    [Fact]
    public void Apply_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => PlainTextDocument.Apply(null!, [], spans: null));
        Assert.Throws<ArgumentNullException>(() => PlainTextDocument.Apply("a", null!, spans: null));
        Assert.Throws<ArgumentNullException>(() => PlainTextDocument.Apply("a", [null!], spans: null));
    }
}
