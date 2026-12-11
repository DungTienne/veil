using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;
using static Veil.Core.Tests.Documents.Docx.DocxTestFileBuilder;

namespace Veil.Core.Tests.Documents.Docx;

/// <summary>End to end: scan a document full of sensitive values, redact every finding, and look for what is left.</summary>
public sealed class DocxHandlerApplyEndToEndTests : DocxApplyTestBase
{
    private static readonly string[] _sensitiveValues =
    [
        "0912345678", "0987654321", "0901234567", "0911223344", "0933445566", "0944556677", "0955667788", "0966778899", "0977889900",
        "an.nguyen@example.com", "tran.b@example.com", "le.c@example.com", "pham.d@example.com", "vo.e@example.com",
    ];

    private DocumentSource CreateFullSample()
    {
        var builder = new DocxTestFileBuilder { GlossaryXml = ParaText("Glossary phone 0911223344") };
        var header = builder.Header(Para(Run("Header mail "), "<w:hyperlink r:id=\"{{LINK:mailto:tran.b@example.com}}\" w:tooltip=\"Mail tran.b@example.com\">" + Run("tran.b@example.com") + "</w:hyperlink>", builder.OleObject("hdr", "OLE-HEADER 0933445566")));
        var footer = builder.Footer(ParaText("Footer phone 0944556677"));
        string complexField = "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> HYPERLINK \"mailto:le.c@example.com\" </w:instrText></w:r>"
            + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>" + Run("le.c@example.com") + "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        string deletedRow = Row([CellText("Deleted row 0955667788")], propertiesXml: $"<w:del {Revision}/>");
        builder.Add(
            ParaRuns("Liên hệ: 0912", " 345", "678 hoặc an.nguyen@", "example.com"),
            Para(Run("Inserted "), Inserted(Run("0987654321")), Deleted(" deleted pham.d@example.com 0901234567")),
            Para(complexField),
            Para("<w:hyperlink r:id=\"{{LINK:mailto:an.nguyen@example.com}}\" w:tooltip=\"Write an.nguyen@example.com\">" + Run("write") + "</w:hyperlink>"),
            Para(Picture(1, "Photo of 0966778899", "Title vo.e@example.com")),
            Para(Run("holder"), TextBox(2, ParaText("Box phone 0977889900"))),
            Table(TextRow("Name", "Phone"), TextRow("An", "0901234567"), deletedRow),
            "<w:sdt><w:sdtContent>" + ParaText("Control tran.b@example.com") + "</w:sdtContent></w:sdt>",
            Para(builder.OleObject("body", "OLE-BODY 0912345678", asPackage: true)),
            ParaText("Plain text"),
            builder.SectionBreak(header, footer));
        builder.AddFootnote(1, ParaText("Footnote 0912345678"));
        builder.AddEndnote(1, ParaText("Endnote an.nguyen@example.com"));
        builder.AddComment(ParaText("Comment 0987654321"));
        builder.AddChart("Chart of 0933445566", "Axis", userShapeText: "Chart note le.c@example.com", cachedCategory: "Cached 0944556677", workbookContent: "SHEET 0955667788 pham.d@example.com");
        builder.AddSmartArt("Smart 0966778899");
        builder.AddSmartArtDrawing("Smart 0966778899");
        builder.AddCustomXml("<?xml version=\"1.0\" encoding=\"utf-8\"?><person xmlns=\"urn:test\"><phone>0977889900</phone><mail>vo.e@example.com</mail></person>");
        return Save(builder);
    }

    [Fact]
    public async Task ApplyAsync_EveryFindingOfTheDefaultProfile_LeavesNothingToFindAgainAsync()
    {
        var source = CreateFullSample();
        var segments = await ExtractAsync(source);
        List<TextEdit> edits = BuildDefaultEdits(segments, out Scanner scanner, out var map);
        Assert.True(edits.Count >= 20, "The sample should hold many findings.");
        string before = AllText(source.FilePath!);
        Assert.All(_sensitiveValues.Where(value => value != "0901234567" || before.Contains(value, StringComparison.Ordinal)), value => Assert.Contains(value, before, StringComparison.Ordinal));

        var (output, report) = await ApplyAsync(source, edits);

        // Nothing is found again, and no stored copy of a value survives in any part of the package.
        var after = await ExtractAsync(output);
        Assert.NotEmpty(after);
        Assert.All(after, segment => Assert.Empty(scanner.Scan(segment, map.IsGenerated).Findings));
        string allText = AllText(output.FilePath!);
        Assert.All(_sensitiveValues, value => Assert.DoesNotContain(value, allText, StringComparison.Ordinal));
        Assert.DoesNotContain("OLE-", allText, StringComparison.Ordinal);
        Assert.DoesNotContain("SHEET", allText, StringComparison.Ordinal);
        Assert.Equal(new DocxApplyReport(AcceptedRevisions: 3, HasCharts: true, RemovedChartWorkbooks: 1, RemovedEmbeddedObjects: 2), report);
        AssertNoNewValidationErrors(source.FilePath!, output.FilePath!);
    }

    [Fact]
    public async Task ApplyAsync_TheOutput_CanBeOpenedByTheSdkAndByTheReaderAgainAsync()
    {
        var source = CreateFullSample();
        var (output, _) = await ApplyAsync(source, []);

        using (var document = WordprocessingDocument.Open(output.FilePath!, false))
        {
            Assert.NotNull(document.MainDocumentPart!.Document!.Body);
        }

        // The second pass has nothing left to accept or remove.
        var (again, report) = await ApplyAsync(output, [], "again.docx");
        Assert.Equal(new DocxApplyReport(0, true, 0, 0), report);
        Assert.Equal(Texts(await ExtractAsync(output)), Texts(await ExtractAsync(again)));
    }

    [Fact]
    public async Task ApplyAsync_OutputStreamWithOldContent_IsReplacedAndLeftReadableAtTheStartAsync()
    {
        var source = SaveBody(ParaText("call 0912345678"));
        TextSegment segment = Assert.Single(await ExtractAsync(source));
        using var stream = new MemoryStream(new byte[100_000]);
        stream.Position = 5;

        await new DocxHandler().ApplyAsync(source, stream, [Replace(segment, "0912345678", "[P]")], Token);

        Assert.Equal(0, stream.Position);
        using var document = WordprocessingDocument.Open(stream, false);
        Assert.Contains("call [P]", document.MainDocumentPart!.Document!.InnerText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_BadEdits_ThrowArgumentExceptionAsync()
    {
        var source = SaveBody(ParaText("call 0912345678"), ParaText("   "), Para(Run("x")));
        TextSegment segment = (await ExtractAsync(source))[0];
        DocxLocation location = Location(segment);
        var handler = new DocxHandler();

        TextEdit[][] invalid =
        [
            [new TextEdit(new TextLocation(source.DocumentId, 0), 0, 1, "x")],
            [new TextEdit(location with { DocumentId = "another.docx" }, 0, 1, "x")],
            [new TextEdit(location with { Paragraph = 99 }, 0, 1, "x")],
            [new TextEdit(location with { Paragraph = 1 }, 0, 1, "x")],
            [new TextEdit(location with { Part = DocxPart.Footnote }, 0, 1, "x")],
            [new TextEdit(location with { Content = DocxContent.FieldCode }, 0, 1, "x")],
            [new TextEdit(location with { Content = DocxContent.DeletedText }, 0, 1, "x")],
            [new TextEdit(location with { Index = 1 }, 0, 1, "x")],
            [new TextEdit(location, -1, 1, "x")],
            [new TextEdit(location, 0, -1, "x")],
            [new TextEdit(location, 10, 99, "x")],
            [new TextEdit(location, segment.Text.Length + 1, 0, "x")],
            [new TextEdit(location, 0, 5, "x"), new TextEdit(location, 3, 5, "y")],
        ];
        foreach (TextEdit[] edits in invalid)
        {
            using var output = new MemoryStream();
            await Assert.ThrowsAsync<ArgumentException>(() => handler.ApplyAsync(source, output, edits, Token));
        }

        // A null edit or replacement is a program error.
        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentNullException>(() => handler.ApplyAsync(source, stream, [null!], Token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => handler.ApplyAsync(source, stream, [new TextEdit(location, 0, 1, null!)], Token));
    }

    [Fact]
    public async Task ApplyAsync_EditAtTheEndOfTheText_InsertsThereAsync()
    {
        var source = SaveBody(ParaText("end"));
        TextSegment segment = Assert.Single(await ExtractAsync(source));

        var (output, _) = await ApplyAsync(source, [new TextEdit(segment.Location, 3, 0, " added")]);

        Assert.Equal("end added", Assert.Single(BodyTexts(await ExtractAsync(output))));
    }

    [Fact]
    public async Task ApplyAsync_Cancelled_ThrowsOperationCanceledAndLeavesTheSourceAsync()
    {
        var source = SaveBody(ParaText("call 0912345678"));
        string before = Hash(source.FilePath!);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var output = new MemoryStream();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new DocxHandler().ApplyAsync(source, output, [], cancelled.Token));

        Assert.Equal(before, Hash(source.FilePath!));
    }

    [Fact]
    public async Task ApplyAsync_CancelledWhileWriting_StopsAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add([.. Enumerable.Range(0, 3000).Select(i => ParaText($"paragraph {i}"))]);
        var source = Save(builder);
        using var cts = new CancellationTokenSource();
        using var output = new MemoryStream();

        Task task = new DocxHandler().ApplyAsync(source, output, [], cts.Token);
        await cts.CancelAsync();

        // Either the cancellation arrived in time, or the work was already done; both end without another error.
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
            // expected
        }
    }

    [Fact]
    public async Task ApplyAsync_DamagedSource_ThrowsDocumentReadExceptionAsync()
    {
        DocumentSource source = WriteBytes("PK not really a package"u8.ToArray());
        using var output = new MemoryStream();

        DocumentReadException error = await Assert.ThrowsAsync<DocumentReadException>(() => new DocxHandler().ApplyAsync(source, output, [], Token));

        Assert.Equal(FileErrorCode.Corrupted, error.Code);
    }

    [Fact]
    public async Task ApplyAsync_FailedApply_LeavesTheSourceUnchangedAsync()
    {
        var source = SaveBody(ParaText("call 0912345678"));
        string before = Hash(source.FilePath!);
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(() => new DocxHandler().ApplyAsync(source, output, [new TextEdit(new DocxLocation(source.DocumentId, DocxPart.Body, 0, 5), 0, 1, "x")], Token));

        Assert.Equal(before, Hash(source.FilePath!));
    }
}
