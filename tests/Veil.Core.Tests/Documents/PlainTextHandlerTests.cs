using System.Text;
using Veil.Core.Documents;
using Veil.Core.Documents.PlainText;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Documents;

public sealed class PlainTextHandlerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<List<TextSegment>> ExtractAsync(string text, CancellationToken ct)
    {
        var segments = new List<TextSegment>();
        await foreach (TextSegment segment in new PlainTextHandler().ExtractAsync(DocumentSource.FromText(text), ct))
        {
            segments.Add(segment);
        }

        return segments;
    }

    private static async Task<byte[]> ApplyAsync(string text, params TextEdit[] edits)
    {
        using var output = new MemoryStream();
        await new PlainTextHandler().ApplyAsync(DocumentSource.FromText(text), output, edits, Token);
        return output.ToArray();
    }

    [Fact]
    public void Type_IsPlainText()
    {
        Assert.Equal(DocumentType.PlainText, new PlainTextHandler().Type);
    }

    [Fact]
    public async Task ExtractAsync_Text_ReturnsOneSegmentPerNonBlankLineAsync()
    {
        var segments = await ExtractAsync("first\r\n\r\nthird\nfourth\rfifth\n", Token);

        Assert.Equal(["first", "third", "fourth", "fifth"], segments.Select(segment => segment.Text));
        Assert.Equal([0, 2, 3, 4], segments.Select(segment => Assert.IsType<TextLocation>(segment.Location).SegmentIndex));
        Assert.All(segments, segment => Assert.Equal("text", segment.Location.DocumentId));
        Assert.All(segments, segment => Assert.Null(segment.Context));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\r\n")]
    public async Task ExtractAsync_EmptyOrBlankText_ReturnsNothingAsync(string text)
    {
        Assert.Empty(await ExtractAsync(text, Token));
    }

    [Fact]
    public void ExtractAsync_FileSource_ThrowsArgumentExceptionAtTheCall()
    {
        var handler = new PlainTextHandler();

        Assert.Throws<ArgumentException>(() => handler.ExtractAsync(DocumentSource.FromFile("report.docx"), Token));
    }

    [Fact]
    public void ExtractAsync_NullSource_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new PlainTextHandler().ExtractAsync(null!, Token));
    }

    [Fact]
    public async Task ExtractAsync_CancelledToken_ThrowsOperationCanceledExceptionAsync()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ExtractAsync("a\nb", cts.Token));
    }

    [Fact]
    public async Task ExtractAsync_CancelledWhileEnumerating_StopsAsync()
    {
        using var cts = new CancellationTokenSource();
        var handler = new PlainTextHandler();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (TextSegment segment in handler.ExtractAsync(DocumentSource.FromText("a\nb\nc"), cts.Token))
            {
                Assert.Equal("a", segment.Text);
                await cts.CancelAsync();
            }
        });
    }

    [Fact]
    public async Task ApplyAsync_Edits_WritesUtf8WithoutBomAndKeepsLineBreaksAsync()
    {
        const string Text = "Gọi 0912345678\r\n\r\nKết thúc\n";
        var edit = new TextEdit(new TextLocation("text", 0), 4, 10, "[SĐT_001]");

        byte[] bytes = await ApplyAsync(Text, edit);

        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal("Gọi [SĐT_001]\r\n\r\nKết thúc\n", new UTF8Encoding(false).GetString(bytes));
        Assert.Equal(new UTF8Encoding(false).GetBytes("Gọi [SĐT_001]\r\n\r\nKết thúc\n"), bytes);
    }

    [Fact]
    public async Task ApplyAsync_NoEdits_WritesTheOriginalTextAsync()
    {
        byte[] bytes = await ApplyAsync("a\rb");

        Assert.Equal("a\rb", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task ApplyAsync_EmptyText_WritesNothingAsync()
    {
        Assert.Empty(await ApplyAsync(string.Empty));
    }

    [Fact]
    public async Task ApplyAsync_Output_IsLeftOpenForTheCallerAsync()
    {
        using var output = new MemoryStream();

        await new PlainTextHandler().ApplyAsync(DocumentSource.FromText("abc"), output, [], Token);

        Assert.True(output.CanWrite);
    }

    [Fact]
    public async Task ApplyAsync_ExtractedSegmentsAndEdits_RoundTripAsync()
    {
        const string Text = "name: AAA\nplain\nname: BBB";
        var handler = new PlainTextHandler();
        var source = DocumentSource.FromText(Text);
        var edits = new List<TextEdit>();
        await foreach (TextSegment segment in handler.ExtractAsync(source, Token))
        {
            int index = segment.Text.IndexOf("AAA", StringComparison.Ordinal);
            if (index >= 0)
            {
                edits.Add(new TextEdit(segment.Location, index, 3, "[X]"));
            }
        }

        using var output = new MemoryStream();
        await handler.ApplyAsync(source, output, edits, Token);

        Assert.Equal("name: [X]\nplain\nname: BBB", Encoding.UTF8.GetString(output.ToArray()));
        Assert.Equal(Text, source.Text);
    }

    [Fact]
    public async Task ApplyAsync_FileSource_ThrowsArgumentExceptionAsync()
    {
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(
            () => new PlainTextHandler().ApplyAsync(DocumentSource.FromFile("report.docx"), output, [], Token));
    }

    [Fact]
    public async Task ApplyAsync_OverlappingEdits_ThrowsArgumentExceptionAndWritesNothingAsync()
    {
        using var output = new MemoryStream();
        TextEdit[] edits =
        [
            new(new TextLocation("text", 0), 0, 3, "x"),
            new(new TextLocation("text", 0), 2, 3, "y"),
        ];

        await Assert.ThrowsAsync<ArgumentException>(
            () => new PlainTextHandler().ApplyAsync(DocumentSource.FromText("abcdef"), output, edits, Token));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task ApplyAsync_EditBeyondItsLine_ThrowsArgumentExceptionAsync()
    {
        using var output = new MemoryStream();
        var edit = new TextEdit(new TextLocation("text", 0), 0, 10, "x");

        await Assert.ThrowsAsync<ArgumentException>(
            () => new PlainTextHandler().ApplyAsync(DocumentSource.FromText("abc\ndef"), output, [edit], Token));
    }

    [Fact]
    public async Task ApplyAsync_CancelledToken_ThrowsOperationCanceledExceptionAndWritesNothingAsync()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var output = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new PlainTextHandler().ApplyAsync(DocumentSource.FromText("abc"), output, [], cts.Token));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task ApplyAsync_NullArguments_ThrowAsync()
    {
        var handler = new PlainTextHandler();
        var source = DocumentSource.FromText("a");

        await Assert.ThrowsAsync<ArgumentNullException>(() => handler.ApplyAsync(null!, new MemoryStream(), [], Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => handler.ApplyAsync(source, null!, [], Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => handler.ApplyAsync(source, new MemoryStream(), null!, Token));
    }
}
