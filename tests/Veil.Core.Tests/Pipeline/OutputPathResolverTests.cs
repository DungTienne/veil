using Veil.Core.Documents;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>Where the new files of an export go and how they are named (F06).</summary>
public sealed class OutputPathResolverTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-paths-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Source(string relative, bool create = true)
    {
        string path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (create)
        {
            File.WriteAllText(path, "x");
        }

        return path;
    }

    private static string Reserve(OutputPathResolver resolver, string source)
    {
        Assert.True(resolver.TryReserve(source, out string? path, out FileErrorCode? error), $"Refused with {error}.");
        Assert.Null(error);
        return path;
    }

    [Fact]
    public void TryReserve_SubfolderMode_PutsTheFileInVeilCleanedNextToTheSource()
    {
        var resolver = new OutputPathResolver(OutputFolderMode.SubfolderBesideSource, null, "_cleaned");
        string source = Source(@"in\report.docx");

        string path = Reserve(resolver, source);

        Assert.Equal(Path.Combine(_folder, "in", "Veil_cleaned", "report_cleaned.docx"), path);
        Assert.False(Directory.Exists(Path.Combine(_folder, "in", "Veil_cleaned")));
    }

    [Fact]
    public void TryReserve_BesideSourceMode_UsesTheFolderOfTheSource()
    {
        var resolver = new OutputPathResolver(OutputFolderMode.BesideSource, null, "_cleaned");

        string path = Reserve(resolver, Source(@"in\report.xlsx"));

        Assert.Equal(Path.Combine(_folder, "in", "report_cleaned.xlsx"), path);
    }

    [Fact]
    public void TryReserve_CustomMode_UsesTheCustomFolder()
    {
        string custom = Path.Combine(_folder, "out");
        var resolver = new OutputPathResolver(OutputFolderMode.Custom, custom, "_x");

        string path = Reserve(resolver, Source(@"in\report.docx"));

        Assert.Equal(Path.Combine(custom, "report_x.docx"), path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryReserve_CustomModeWithoutAFolder_FallsBackToTheSubfolder(string? custom)
    {
        var resolver = new OutputPathResolver(OutputFolderMode.Custom, custom, "_cleaned");

        string path = Reserve(resolver, Source(@"in\report.docx"));

        Assert.Equal(Path.Combine(_folder, "in", "Veil_cleaned", "report_cleaned.docx"), path);
    }

    [Theory]
    [InlineData("old.xls", "old_cleaned.xlsx")]
    [InlineData("old.XLS", "old_cleaned.xlsx")]
    [InlineData("data.XLSX", "data_cleaned.XLSX")]
    [InlineData("a.b.docx", "a.b_cleaned.docx")]
    [InlineData("tên Việt.docx", "tên Việt_cleaned.docx")]
    public void TryReserve_Name_KeepsTheStemAndTheExtensionExceptForXls(string source, string expected)
    {
        var resolver = new OutputPathResolver(OutputFolderMode.BesideSource, null, "_cleaned");

        string path = Reserve(resolver, Source(source));

        Assert.Equal(Path.Combine(_folder, expected), path);
    }

    [Fact]
    public void TryReserve_TargetExistsOnDisk_AddsTheNextFreeNumber()
    {
        var resolver = new OutputPathResolver(OutputFolderMode.BesideSource, null, "_cleaned");
        string source = Source("report.docx");
        Source("report_cleaned.docx");
        Source("report_cleaned (2).docx");

        string path = Reserve(resolver, source);

        Assert.Equal(Path.Combine(_folder, "report_cleaned (3).docx"), path);
    }

    [Fact]
    public void TryReserve_SameNameFromAnotherSourceOfTheExport_AddsANumberEvenIfCaseDiffers()
    {
        string custom = Path.Combine(_folder, "out");
        var resolver = new OutputPathResolver(OutputFolderMode.Custom, custom, "_cleaned");

        string first = Reserve(resolver, Source(@"a\Report.docx"));
        string second = Reserve(resolver, Source(@"b\report.docx"));
        string third = Reserve(resolver, Source(@"c\REPORT.docx"));

        Assert.Equal(Path.Combine(custom, "Report_cleaned.docx"), first);
        Assert.Equal(Path.Combine(custom, "report_cleaned (2).docx"), second);
        Assert.Equal(Path.Combine(custom, "REPORT_cleaned (3).docx"), third);
    }

    [Fact]
    public void TryReserve_SameSourceTwice_GivesTwoDifferentPaths()
    {
        var resolver = new OutputPathResolver(OutputFolderMode.BesideSource, null, "_cleaned");
        string source = Source("report.docx");

        string first = Reserve(resolver, source);
        string second = Reserve(resolver, source);

        Assert.NotEqual(first, second, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryReserve_NameThatEqualsTheSource_IsRefused()
    {
        var resolver = new OutputPathResolver(OutputFolderMode.BesideSource, null, string.Empty);
        string source = Source("report.docx");

        bool reserved = resolver.TryReserve(source, out string? path, out FileErrorCode? error);

        Assert.False(reserved);
        Assert.Null(path);
        Assert.Equal(FileErrorCode.OutputSameAsSource, error);
    }

    [Fact]
    public void TryReserve_CustomFolderThatIsTheSourceFolderWithEmptySuffix_IsRefusedWhateverTheCase()
    {
        var resolver = new OutputPathResolver(OutputFolderMode.Custom, Path.Combine(_folder, "IN"), string.Empty);
        string source = Source(@"in\Report.docx");

        bool reserved = resolver.TryReserve(source, out _, out FileErrorCode? error);

        Assert.False(reserved);
        Assert.Equal(FileErrorCode.OutputSameAsSource, error);
    }

    [Fact]
    public void TryReserve_SuffixWithACharacterThatIsNotAllowedInAName_IsRefused()
    {
        var resolver = new OutputPathResolver(OutputFolderMode.BesideSource, null, @"_a\b");

        bool reserved = resolver.TryReserve(Source("report.docx"), out string? path, out FileErrorCode? error);

        Assert.False(reserved);
        Assert.Null(path);
        Assert.Equal(FileErrorCode.OutputNotWritable, error);
    }

    [Fact]
    public async Task TryReserve_ManyThreadsWithTheSameName_GiveDistinctPathsAsync()
    {
        string custom = Path.Combine(_folder, "out");
        var resolver = new OutputPathResolver(OutputFolderMode.Custom, custom, "_cleaned");
        string[] sources = [.. Enumerable.Range(0, 40).Select(i => Source($@"s{i}\report.docx"))];

        string[] paths = await Task.WhenAll(sources.Select(source => Task.Run(() => Reserve(resolver, source), TestContext.Current.CancellationToken)));

        Assert.Equal(sources.Length, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(Path.Combine(custom, "report_cleaned.docx"), paths);
        Assert.Contains(Path.Combine(custom, "report_cleaned (40).docx"), paths);
    }

    [Fact]
    public void TryReserve_BlankSource_Throws() =>
        Assert.Throws<ArgumentException>(() => new OutputPathResolver(OutputFolderMode.BesideSource, null, "_cleaned").TryReserve(" ", out _, out _));
}
