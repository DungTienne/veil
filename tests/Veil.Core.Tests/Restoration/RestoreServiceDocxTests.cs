using System.Xml.Linq;
using DocumentFormat.OpenXml.Packaging;
using Veil.Core.Documents;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Restoration;
using Veil.Core.Tests.Documents.Docx;
using Xunit;

namespace Veil.Core.Tests.Restoration;

/// <summary>
/// End to end on Word files: export with a recovery key, change the clean file the way an AI would (fonts, a new paragraph, a
/// code split over runs, a bent code, a lost code, a made-up code), then analyze and restore. All data is fake.
/// </summary>
public sealed class RestoreServiceDocxTests : RestoreTestBase
{
    private const string FirstPhone = "0912 345 678";
    private const string SecondSpellingOfFirstPhone = "+84912345678";
    private const string Email = "a.nguyen@example.com";
    private const string LostPhone = "0933445566";
    private const string CommentPhone = "0987654321";

    private sealed record Scenario(string AiFile, RecoveryKey Key, string PhoneCode, string EmailCode, string LostCode, string CommentCode);

    // The original: a body with four sensitive values and a header and a comment with one each; the clean copy is changed like an
    // AI would change it.
    private async Task<Scenario> CreateAiFileAsync()
    {
        var builder = new DocxTestFileBuilder();
        DocxTestFileBuilder.HeaderFooterSpec header = builder.Header(DocxTestFileBuilder.ParaText($"Hotline {FirstPhone}"));
        builder.FinalSection(header);
        builder.Add(
            DocxTestFileBuilder.ParaText("Biên bản làm việc"),
            DocxTestFileBuilder.ParaText($"Điện thoại: {FirstPhone}"),
            DocxTestFileBuilder.ParaText($"Email: {Email}"),
            DocxTestFileBuilder.ParaText($"Liên hệ phụ: {LostPhone}"),
            DocxTestFileBuilder.ParaText($"Gọi lại số {SecondSpellingOfFirstPhone} vào chiều nay"),
            DocxTestFileBuilder.ParaText($"Email thay thế: {Email}"));
        builder.AddComment(DocxTestFileBuilder.ParaText($"Gọi {CommentPhone}"));
        string original = builder.Save(PathOf(@"in\bao-cao.docx"));
        (IReadOnlyList<FileExportResult> files, RecoveryKey key) = await ExportWithKeyAsync(original);

        string ai = CopyAsAiFile(files[0].OutputPath!, @"ai\ket-qua.docx");
        var scenario = new Scenario(ai, key, CodeOf(key, FirstPhone), CodeOf(key, Email), CodeOf(key, LostPhone), CodeOf(key, CommentPhone));

        using (WordprocessingDocument document = WordprocessingDocument.Open(ai, true))
        {
            document.PackageProperties.Creator = "Tác giả của AI";
            document.PackageProperties.Title = "Tiêu đề của AI";
        }

        EditPart(ai, "word/document.xml", document => ChangeLikeAnAi(document, scenario));
        EditPart(ai, FindPart(ai, "word/header"), document => document.Descendants(W + "r").First().AddFirst(RunProperties(Bold(), Color("0000FF"))));
        return scenario;
    }

    private static void ChangeLikeAnAi(XDocument document, Scenario scenario)
    {
        XElement body = document.Root!.Element(W + "body")!;
        XElement Paragraph(string containing) => body.Descendants(W + "p").Single(paragraph => paragraph.Value.Contains(containing, StringComparison.Ordinal));

        // A heading in another font, size and color.
        Paragraph("Biên bản làm việc").Element(W + "r")!.AddFirst(
            RunProperties(new XElement(W + "rFonts", new XAttribute(W + "ascii", "Arial")), Bold(), Color("FF0000")));

        // The code is split over three runs with different formats (bold red text, an italic half and an underlined half).
        XElement phone = Paragraph("Điện thoại:");
        phone.RemoveNodes();
        phone.Add(
            Run("Điện thoại: ", RunProperties(Bold(), Color("FF0000"))),
            Run(scenario.PhoneCode[..5], RunProperties(Italic())),
            Run(scenario.PhoneCode[5..], RunProperties(Underline())));

        // One code in lower case, one without brackets, one lost, one that the key does not have, one label that is not in the key.
        Paragraph("Email:").Descendants(W + "t").Single().Value = $"Email: {scenario.EmailCode.ToLowerInvariant()}";
        Paragraph("Gọi lại số").Descendants(W + "t").Single().Value = $"Gọi lại số {scenario.PhoneCode.Trim('[', ']')} vào chiều nay";
        Paragraph("Liên hệ phụ").Descendants(W + "t").Single().Value = "Liên hệ phụ: (AI đã bỏ số này)";

        // A paragraph the AI adds, with its own paragraph and run properties.
        var added = new XElement(
            W + "p",
            new XElement(W + "pPr", new XElement(W + "jc", new XAttribute(W + "val", "center"))),
            Run("Tóm tắt do AI viết", RunProperties(new XElement(W + "rFonts", new XAttribute(W + "ascii", "Courier New")), new XElement(W + "sz", new XAttribute(W + "val", "32")))),
            Run(" [SĐT_099] và [MÃ_LẠ_001]"));
        Paragraph("Biên bản làm việc").AddAfterSelf(added);
    }

    [Fact]
    public async Task AnalyzeAsync_AiEditedDocx_CountsExactBentUnknownAndLostCodesAsync()
    {
        Scenario scenario = await CreateAiFileAsync();

        RestoreAnalysis analysis = await CreateService().AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreFileAnalysis file = Assert.Single(analysis.Files);
        Assert.True(file.IsRead);
        Assert.Equal(DocumentType.Docx, file.Type);

        // Exact: the code split over runs, the one in the header, the second email, the one in the comment.
        Assert.Equal(4, file.ExactCount);
        Assert.Equal(2, file.Pending.Count);
        Assert.Equal([scenario.EmailCode.ToLowerInvariant(), scenario.PhoneCode.Trim('[', ']')], file.Pending.Select(item => item.MatchedText));
        Assert.All(file.Pending, item => Assert.IsType<DocxLocation>(item.Location));
        Assert.Contains("Email:", file.Pending[0].Context.Before, StringComparison.Ordinal);
        Assert.Equal("[SĐT_099]", Assert.Single(file.Unknown).Text);
        Assert.Equal([scenario.LostCode], analysis.LostPseudonyms);
        Assert.True(analysis.LostIsComplete);
        Assert.Equal(new[] { scenario.PhoneCode, scenario.EmailCode, scenario.CommentCode }.Order(StringComparer.Ordinal), file.FoundPseudonyms.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task RestoreAsync_AllAccepted_PutsTheValuesBackAndKeepsEverythingTheAiChangedAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        string aiHash = Hash(scenario.AiFile);
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        RestoreFileResult file = Assert.Single(result.Files);
        Assert.Equal(RestoreFileStatus.Restored, file.Status);
        Assert.Null(file.Error);
        Assert.Equal(4, file.ExactCount);
        Assert.Equal(2, file.AcceptedFuzzyCount);
        Assert.Equal(0, file.SkippedFuzzyCount);
        Assert.Equal(1, file.UnknownCount);
        Assert.Equal(6, result.TotalRestored);

        // Next to the AI file, with the suffix; the AI file did not change and no temporary file is left.
        Assert.Equal(PathOf(@"ai\ket-qua_restored.docx"), file.OutputPath);
        Assert.Equal(aiHash, Hash(scenario.AiFile));
        Assert.Empty(TemporaryFiles());
        Assert.True(file.OutputSize > 0);

        // The values are back, as first written (a second spelling of the phone comes back as the first one).
        List<string> texts = await TextsAsync(file.OutputPath!);
        Assert.Contains($"Điện thoại: {FirstPhone}", texts);
        Assert.Contains($"Email: {Email}", texts);
        Assert.Contains($"Gọi lại số {FirstPhone} vào chiều nay", texts);
        Assert.Contains($"Email thay thế: {Email}", texts);
        Assert.Contains($"Hotline {FirstPhone}", texts);
        Assert.Contains($"Gọi {CommentPhone}", texts);

        // What the AI wrote stays: the lost value is not back, the made-up code stays as written, the new paragraph is there.
        Assert.Contains("Liên hệ phụ: (AI đã bỏ số này)", texts);
        Assert.Contains("Tóm tắt do AI viết [SĐT_099] và [MÃ_LẠ_001]", texts);
        Assert.DoesNotContain(texts, text => text.Contains(LostPhone, StringComparison.Ordinal) || text.Contains(scenario.PhoneCode, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RestoreAsync_AiFormatting_StaysTheSameAsInTheAiFileAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        string output = result.Files[0].OutputPath!;

        // Every paragraph has the paragraph and run properties the AI gave it (the split code keeps its three runs).
        XDocument before = ReadPart(scenario.AiFile, "word/document.xml");
        XDocument after = ReadPart(output, "word/document.xml");
        Assert.Equal(ParagraphFormats(before), ParagraphFormats(after));
        Assert.Contains(ParagraphFormats(after), format => format.Contains("Courier New", StringComparison.Ordinal) && format.Contains("<w:jc", StringComparison.Ordinal));
        Assert.Contains(ParagraphFormats(after), format => format.Contains("Arial", StringComparison.Ordinal) && format.Contains("FF0000", StringComparison.Ordinal));

        // The header keeps the format the AI gave it, and the properties of the file are the ones of the AI file.
        string headerPart = FindPart(output, "word/header");
        Assert.Equal(ParagraphFormats(ReadPart(scenario.AiFile, FindPart(scenario.AiFile, "word/header"))), ParagraphFormats(ReadPart(output, headerPart)));
        using WordprocessingDocument restored = WordprocessingDocument.Open(output, false);
        Assert.Equal("Tác giả của AI", restored.PackageProperties.Creator);
        Assert.Equal("Tiêu đề của AI", restored.PackageProperties.Title);
    }

    [Fact]
    public async Task RestoreAsync_NoFuzzyAccepted_LeavesTheBentCodesAsWrittenAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.None, Parallel, ct: Token);

        RestoreFileResult file = result.Files[0];
        Assert.Equal(RestoreFileStatus.Restored, file.Status);
        Assert.Equal(4, file.ExactCount);
        Assert.Equal(0, file.AcceptedFuzzyCount);
        Assert.Equal(2, file.SkippedFuzzyCount);
        List<string> texts = await TextsAsync(file.OutputPath!);
        Assert.Contains($"Email: {scenario.EmailCode.ToLowerInvariant()}", texts);
        Assert.Contains($"Gọi lại số {scenario.PhoneCode.Trim('[', ']')} vào chiều nay", texts);
        Assert.Contains($"Điện thoại: {FirstPhone}", texts);
    }

    [Fact]
    public async Task RestoreAsync_OnlyOneBentCodeAccepted_RestoresOnlyThatOneAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);
        PendingRestoreItem email = Assert.Single(analysis.Files[0].Pending, item => item.Pseudonym == scenario.EmailCode);

        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.Only([email.Id]), Parallel, ct: Token);

        RestoreFileResult file = result.Files[0];
        Assert.Equal(1, file.AcceptedFuzzyCount);
        Assert.Equal(1, file.SkippedFuzzyCount);
        List<string> texts = await TextsAsync(file.OutputPath!);
        Assert.Contains($"Email: {Email}", texts);
        Assert.Contains($"Gọi lại số {scenario.PhoneCode.Trim('[', ']')} vào chiều nay", texts);
    }

    [Fact]
    public async Task RestoreAsync_ResultDoesNotPrintTheOriginalValuesAsync()
    {
        Scenario scenario = await CreateAiFileAsync();
        RestoreService service = CreateService();
        RestoreAnalysis analysis = await service.AnalyzeAsync([scenario.AiFile], PseudonymLookup.From(scenario.Key), Parallel, ct: Token);
        RestoreResult result = await service.RestoreAsync(analysis, RestoreChoices.All, Parallel, ct: Token);

        string printed = analysis + analysis.Files[0].ToString() + analysis.Files[0].Pending[0] + result + result.Files[0];

        foreach (string secret in new[] { FirstPhone, Email, LostPhone, CommentPhone })
        {
            Assert.DoesNotContain(secret, printed, StringComparison.Ordinal);
        }
    }
}
