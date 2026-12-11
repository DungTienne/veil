using Veil.Core.Documents;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Tests.Documents.Docx;
using Xunit;
using static Veil.Core.Tests.Metadata.MetadataDocxFixture;

namespace Veil.Core.Tests.Metadata;

/// <summary>The whole export of a document: the handler redacts the text, the cleaner removes the hidden information.</summary>
public sealed class MetadataEndToEndTests : DocxApplyTestBase
{
    [Fact]
    public async Task Export_RedactThenClean_LeavesNoSensitiveValueNameOrPathAsync()
    {
        string sourcePath = Create(
            PathOf("source.docx"),
            DocxTestFileBuilder.ParaText("Gọi 0912345678 hoặc mail an.nguyen@example.com"),
            DocxTestFileBuilder.Table(DocxTestFileBuilder.TextRow("Tên", "SĐT"), DocxTestFileBuilder.TextRow("An", "0987654321")));
        DocumentSource source = DocumentSource.FromFile(sourcePath);
        string hashBefore = Hash(sourcePath);
        var segments = await ExtractAsync(source);
        List<TextEdit> edits = BuildDefaultEdits(segments, out Scanner scanner, out var map);
        Assert.True(edits.Count >= 3);

        var (output, _) = await ApplyAsync(source, edits);
        MetadataReport report;
        await using (var stream = new FileStream(output.FilePath!, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            report = await new MetadataCleaner().CleanAsync(stream, DocumentType.Docx, MetadataOptions.Default with { CustomProperties = true }, Token);
        }

        string all = AllText(output.FilePath!);
        Assert.All([.. People, .. Paths, .. OtherSecrets, CustomValue, DocVarValue, "0912345678", "0987654321", "an.nguyen@example.com"], secret => Assert.DoesNotContain(secret, all, StringComparison.Ordinal));
        Assert.True(report.Total > 20);
        Assert.Equal(hashBefore, Hash(sourcePath));
        AssertNoNewValidationErrors(sourcePath, output.FilePath!);

        // Scanning the exported file again finds nothing.
        var after = await ExtractAsync(output);
        Assert.NotEmpty(after);
        Assert.All(after, segment => Assert.Empty(scanner.Scan(segment, map.IsGenerated).Findings));
    }

    [Fact]
    public async Task Export_CleanWithEverythingOffExceptTheSwitch_StillKeepsTheOutputOpenableAsync()
    {
        string sourcePath = Create(PathOf("source.docx"), DocxTestFileBuilder.ParaText("Gọi 0912345678"));
        DocumentSource source = DocumentSource.FromFile(sourcePath);
        List<TextEdit> edits = BuildDefaultEdits(await ExtractAsync(source), out _, out _);

        var (output, _) = await ApplyAsync(source, edits);
        await using (var stream = new FileStream(output.FilePath!, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await new MetadataCleaner().CleanAsync(stream, DocumentType.Docx, new MetadataOptions(Enabled: true, Authors: false, CompanyManager: false, Comments: false), Token);
        }

        AssertNoNewValidationErrors(sourcePath, output.FilePath!);
        Assert.Contains("Comment text", AllText(output.FilePath!), StringComparison.Ordinal);
    }
}
