using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;
using Veil.Core.Tests.Documents.Docx;
using Xunit;

namespace Veil.Core.Tests.Restoration;

/// <summary>
/// Restoring a Word file in which the AI left tracked changes (plan 24 decision 12): the revisions stay as the AI wrote them, and
/// the codes inside inserted, deleted and moved text are replaced like any other. All data is fake.
/// </summary>
public sealed class RestoreServiceDocxRevisionsTests : RestoreTestBase
{
    private const string FirstPhone = "0912 345 678";
    private const string SecondPhone = "0933445566";
    private const string Email = "a.nguyen@example.com";
    private const string Revision = "w:id=\"7\" w:author=\"AI Assistant\" w:date=\"2026-12-01T08:30:00Z\"";

    private static readonly HashSet<string> _revisionNames =
    [
        "ins", "del", "moveFrom", "moveTo", "rPrChange", "pPrChange", "moveFromRangeStart", "moveFromRangeEnd", "moveToRangeStart", "moveToRangeEnd",
    ];

    private sealed record Scenario(string AiFile, RecoveryKey Key, string PhoneCode, string SecondCode, string EmailCode);

    private async Task<Scenario> CreateAiFileAsync()
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(
            DocxTestFileBuilder.ParaText($"Điện thoại: {FirstPhone}"),
            DocxTestFileBuilder.ParaText($"Email: {Email}"),
            DocxTestFileBuilder.ParaText($"Phụ: {SecondPhone}"));
        string original = builder.Save(PathOf(@"in\bao-cao.docx"));
        (IReadOnlyList<FileExportResult> files, RecoveryKey key) = await ExportWithKeyAsync(original);
        string ai = CopyAsAiFile(files[0].OutputPath!, @"ai\ket-qua.docx");
        var scenario = new Scenario(ai, key, CodeOf(key, FirstPhone), CodeOf(key, SecondPhone), CodeOf(key, Email));

        EditPart(ai, "word/document.xml", document => WriteTrackedChanges(document, scenario));
        return scenario;
    }

    // The AI rewrites the body with tracked changes: an insertion, a deletion, a move and a change of formatting; each holds a code.
    private static void WriteTrackedChanges(XDocument document, Scenario scenario)
    {
        XElement body = document.Root!.Element(W + "body")!;
        XElement sectionProperties = body.Element(W + "sectPr")!;
        body.RemoveNodes();
        string xml =
            "<w:root xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">"
            + $"<w:p><w:r><w:t xml:space=\"preserve\">Gọi lại </w:t></w:r><w:ins {Revision}><w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">{scenario.PhoneCode[..4]}</w:t></w:r><w:r><w:t>{scenario.PhoneCode[4..]}</w:t></w:r></w:ins><w:r><w:t xml:space=\"preserve\"> ngay</w:t></w:r></w:p>"
            + $"<w:p><w:r><w:t xml:space=\"preserve\">Trước đây: </w:t></w:r><w:del {Revision}><w:r><w:delText xml:space=\"preserve\">{scenario.SecondCode}</w:delText></w:r></w:del></w:p>"
            + $"<w:p><w:moveFromRangeStart w:id=\"1\" w:name=\"mv\"/><w:moveFrom {Revision}><w:r><w:t xml:space=\"preserve\">Thư: {scenario.EmailCode}</w:t></w:r></w:moveFrom><w:moveFromRangeEnd w:id=\"1\"/></w:p>"
            + $"<w:p><w:moveToRangeStart w:id=\"2\" w:name=\"mv\"/><w:moveTo {Revision}><w:r><w:t xml:space=\"preserve\">Thư: {scenario.EmailCode}</w:t></w:r></w:moveTo><w:moveToRangeEnd w:id=\"2\"/></w:p>"
            + $"<w:p><w:pPr><w:jc w:val=\"center\"/><w:pPrChange {Revision}><w:pPr/></w:pPrChange></w:pPr><w:r><w:rPr><w:i/><w:rPrChange {Revision}><w:rPr/></w:rPrChange></w:rPr><w:t>Số {scenario.SecondCode}</w:t></w:r></w:p>"
            + "</w:root>";
        body.Add(XElement.Parse(xml).Elements());
        body.Add(sectionProperties);
    }

    private static Dictionary<string, List<string>> RevisionSignature(string path) =>
        ReadPartNames(path).ToDictionary(
            name => name,
            name => ReadPart(path, name).Descendants()
                .Where(element => element.Name.Namespace == W && _revisionNames.Contains(element.Name.LocalName))
                .Select(element => element.Name.LocalName + "|" + string.Join(",", element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => $"{a.Name.LocalName}={a.Value}").Order(StringComparer.Ordinal)))
                .ToList());

    private static List<string> ReadPartNames(string path)
    {
        using System.IO.Compression.ZipArchive zip = System.IO.Compression.ZipFile.OpenRead(path);
        return [.. zip.Entries.Select(entry => entry.FullName).Where(name => name.StartsWith("word/", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal) && !name.Contains("/_rels/", StringComparison.Ordinal))];
    }

    private static List<string> ValidationErrors(string path)
    {
        using var document = WordprocessingDocument.Open(path, false);
        return [.. new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Microsoft365).Validate(document).Select(error => $"{error.Path?.PartUri}|{error.Path?.XPath}|{error.Description}")];
    }

    [Fact]
    public async Task AnalyzeAsync_CodesInInsertedDeletedAndMovedText_AreAllFoundAsync()
    {
        Scenario scenario = await CreateAiFileAsync();

        RestoreAnalysis analysis = await CreateService().AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreFileAnalysis file = Assert.Single(analysis.Files);
        Assert.True(file.IsRead);

        // Inserted (split over two runs), deleted, moved from, moved to, and the one in the paragraph with changed formatting.
        Assert.Equal(5, file.ExactCount);
        Assert.Empty(file.Pending);
        Assert.Empty(file.Unknown);
        Assert.Empty(analysis.LostPseudonyms);
    }

    [Fact]
    public async Task RestoreAsync_TrackedChanges_AreKeptAsTheAiWroteThemAndTheCodesInsideAreRestoredAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        string aiHash = Hash(scenario.AiFile);
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        RestoreFileResult file = Assert.Single(result.Files);
        Assert.Equal(RestoreFileStatus.Restored, file.Status);
        Assert.Equal(5, file.ExactCount);
        string output = file.OutputPath!;
        Assert.Equal(aiHash, Hash(scenario.AiFile));

        // Every revision element, with every attribute, is where the AI put it.
        Assert.Equal(RevisionSignature(scenario.AiFile), RevisionSignature(output));
        XDocument body = ReadPart(output, "word/document.xml");
        Assert.Equal(["ins", "del", "moveFrom", "moveTo"], [.. body.Descendants().Where(e => e.Name.Namespace == W && e.Name.LocalName is "ins" or "del" or "moveFrom" or "moveTo").Select(e => e.Name.LocalName)]);

        // The codes are replaced inside the revisions: the inserted run, the deleted text, both ends of the move.
        Assert.Equal(FirstPhone, string.Concat(body.Descendants(W + "ins").Single().Descendants(W + "t").Select(t => t.Value)));
        Assert.Equal(SecondPhone, body.Descendants(W + "del").Single().Descendants(W + "delText").Single().Value);
        Assert.Equal($"Thư: {Email}", string.Concat(body.Descendants(W + "moveFrom").Single().Descendants(W + "t").Select(t => t.Value)));
        Assert.Equal($"Thư: {Email}", string.Concat(body.Descendants(W + "moveTo").Single().Descendants(W + "t").Select(t => t.Value)));
        Assert.Equal($"Số {SecondPhone}", body.Descendants(W + "rPrChange").Single().Parent!.Parent!.Descendants(W + "t").Single().Value);

        // No code is left, the formatting inside the insertion is the one the AI gave it, and Word finds nothing new to complain about.
        string text = AllText(output);
        Assert.DoesNotContain(scenario.PhoneCode, text, StringComparison.Ordinal);
        Assert.DoesNotContain(scenario.SecondCode, text, StringComparison.Ordinal);
        Assert.DoesNotContain(scenario.EmailCode, text, StringComparison.Ordinal);
        Assert.NotEmpty(body.Descendants(W + "ins").Single().Descendants(W + "b"));
        var known = new HashSet<string>(ValidationErrors(scenario.AiFile));
        Assert.All(ValidationErrors(output), error => Assert.Contains(error, known));
    }

    [Fact]
    public async Task RestoreAsync_DeletedTextIsPartOfWhatTheAnalysisSeesAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);
        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        List<TextSegment> segments = await ExtractAsync(result.Files[0].OutputPath!);

        // The deleted text is a segment of its own, and it holds the restored value.
        TextSegment deleted = Assert.Single(segments, segment => segment.Location is DocxLocation { Content: DocxContent.DeletedText } && segment.Text.Contains("0933", StringComparison.Ordinal));
        Assert.Equal(SecondPhone, deleted.Text);
    }
}
