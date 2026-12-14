using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>Collecting the files to scan from dropped files and folders, on empty files in a temp folder.</summary>
public sealed class InputFileCollectorTests : IDisposable
{
    private static readonly IReadOnlySet<string> _none = new HashSet<string>();

    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-collect-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string PathOf(params string[] parts) => Path.Combine([_root, .. parts]);

    // Creates an empty file (and its folders) and returns its full path.
    private string Touch(params string[] parts)
    {
        string path = PathOf(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        return path;
    }

    private string Folder(params string[] parts) => Directory.CreateDirectory(PathOf(parts)).FullName;

    [Fact]
    public void Collect_FolderWithSubfolders_FindsSupportedFilesRecursivelyInNameOrder()
    {
        string b = Touch("b.xlsx");
        string a = Touch("A.docx");
        string deep = Touch("sub", "deeper", "c.xls");
        string inSub = Touch("sub", "d.docx");
        string zed = Touch("zed", "e.xlsx");

        CollectedInputFiles result = InputFileCollector.Collect([_root], _none);

        // Files of a folder come first, then its subfolders; names compare without regard to case.
        Assert.Equal([a, b, inSub, deep, zed], result.Accepted);
        Assert.Empty(result.UnsupportedExtensions);
        Assert.Equal(0, result.UnsupportedCount);
        Assert.Equal(0, result.DuplicateCount);
    }

    [Fact]
    public void Collect_FolderWithOutputSubfolder_DoesNotDescendIntoItAnyCase()
    {
        string kept = Touch("report.docx");
        Touch("Veil_cleaned", "report_cleaned.docx");
        Touch("sub", "VEIL_CLEANED", "x.xlsx");
        string other = Touch("sub", "Veil_cleaned_old", "y.xlsx");

        CollectedInputFiles result = InputFileCollector.Collect([_root], _none);

        Assert.Equal([kept, other], result.Accepted);
    }

    [Fact]
    public void Collect_OutputFolderGivenDirectly_IsWalked()
    {
        string cleaned = Touch("Veil_cleaned", "a_cleaned.docx");

        CollectedInputFiles result = InputFileCollector.Collect([PathOf("Veil_cleaned")], _none);

        Assert.Equal([cleaned], result.Accepted);
    }

    [Fact]
    public void Collect_OfficeTempFiles_AreSkippedEverywhereWithoutBeingCounted()
    {
        string real = Touch("report.docx");
        Touch("~$report.docx");
        Touch("sub", "~$book.xlsx");
        string explicitTemp = Touch("~$other.xlsx");

        CollectedInputFiles fromFolder = InputFileCollector.Collect([_root], _none);
        CollectedInputFiles explicitOnly = InputFileCollector.Collect([explicitTemp], _none);

        Assert.Equal([real], fromFolder.Accepted);
        Assert.Empty(explicitOnly.Accepted);
        Assert.Empty(explicitOnly.UnsupportedExtensions);
        Assert.Equal(0, explicitOnly.UnsupportedCount);
        Assert.Equal(0, explicitOnly.DuplicateCount);
    }

    [Fact]
    public void Collect_HiddenAndSystemEntriesInAFolder_AreSkipped()
    {
        string visible = Touch("visible.docx");
        string hidden = Touch("hidden.docx");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        string system = Touch("system.xlsx");
        File.SetAttributes(system, FileAttributes.System);
        string hiddenFolderFile = Touch("secret", "inside.docx");
        File.SetAttributes(Folder("secret"), FileAttributes.Directory | FileAttributes.Hidden);

        CollectedInputFiles result = InputFileCollector.Collect([_root], _none);

        Assert.Equal([visible], result.Accepted);
        Assert.DoesNotContain(hiddenFolderFile, result.Accepted);
    }

    [Fact]
    public void Collect_HiddenFileGivenDirectly_IsAccepted()
    {
        string hidden = Touch("hidden.docx");
        File.SetAttributes(hidden, FileAttributes.Hidden);

        CollectedInputFiles result = InputFileCollector.Collect([hidden], _none);

        Assert.Equal([hidden], result.Accepted);
    }

    [Fact]
    public void Collect_UnsupportedFilesGivenDirectly_AreListedByDistinctLowercaseExtensionInFirstSeenOrder()
    {
        string pdf = Touch("a.PDF");
        string doc = Touch("b.doc");
        string pdfAgain = Touch("c.pdf");
        string none = Touch("README");
        string good = Touch("d.docx");

        CollectedInputFiles result = InputFileCollector.Collect([pdf, doc, good, pdfAgain, none], _none);

        Assert.Equal([good], result.Accepted);
        Assert.Equal([".pdf", ".doc", string.Empty], result.UnsupportedExtensions);
        Assert.Equal(4, result.UnsupportedCount);
        Assert.Equal(0, result.DuplicateCount);
    }

    [Fact]
    public void Collect_SameUnsupportedFileGivenTwice_CountsOnce()
    {
        string pdf = Touch("a.pdf");

        CollectedInputFiles result = InputFileCollector.Collect([pdf, pdf.ToUpperInvariant()], _none);

        Assert.Equal(1, result.UnsupportedCount);
        Assert.Equal([".pdf"], result.UnsupportedExtensions);
    }

    [Fact]
    public void Collect_PlainTextFile_IsNotAcceptedAndCountsAsUnsupported()
    {
        string text = Touch("notes.txt");

        CollectedInputFiles result = InputFileCollector.Collect([text, PathOf("sub")], _none);

        Assert.Empty(result.Accepted);
        Assert.Equal([".txt"], result.UnsupportedExtensions);
        Assert.Equal(1, result.UnsupportedCount);
    }

    [Fact]
    public void Collect_UnsupportedFilesInsideAFolder_AreIgnoredWithoutBeingCounted()
    {
        string good = Touch("a.xlsx");
        Touch("b.pdf");
        Touch("sub", "c.txt");
        Touch("sub", "d.doc");

        CollectedInputFiles result = InputFileCollector.Collect([_root], _none);

        Assert.Equal([good], result.Accepted);
        Assert.Empty(result.UnsupportedExtensions);
        Assert.Equal(0, result.UnsupportedCount);
        Assert.Equal(0, result.DuplicateCount);
    }

    [Fact]
    public void Collect_FilesAlreadyInTheList_AreLeftOutAndCountedWithoutRegardToCase()
    {
        string old = Touch("old.docx");
        string fresh = Touch("fresh.docx");
        var existing = new HashSet<string>(StringComparer.Ordinal) { old.ToUpperInvariant() };

        CollectedInputFiles result = InputFileCollector.Collect([old, fresh], existing);

        Assert.Equal([fresh], result.Accepted);
        Assert.Equal(1, result.DuplicateCount);
    }

    [Fact]
    public void Collect_SameFileTwiceInOneBatch_IsAcceptedOnceAndCountedOnce()
    {
        string file = Touch("sub", "a.docx");
        Touch("sub", "b.xlsx");

        // The file by itself, by a different spelling of its path, and through its folder.
        CollectedInputFiles result = InputFileCollector.Collect([file, file.ToUpperInvariant(), PathOf("sub")], _none);

        Assert.Equal([file, PathOf("sub", "b.xlsx")], result.Accepted);
        Assert.Equal(2, result.DuplicateCount);
    }

    [Fact]
    public void Collect_RelativeAndUnnormalizedPaths_AreMadeAbsolute()
    {
        string file = Touch("a.docx");
        string roundAbout = Path.Combine(_root, "sub", "..", "a.docx");

        CollectedInputFiles result = InputFileCollector.Collect([roundAbout], _none);

        Assert.Equal([file], result.Accepted);
    }

    [Fact]
    public void Collect_InputOrderIsKeptAcrossFilesAndFolders()
    {
        string z = Touch("z.docx");
        string inFolder = Touch("folder", "a.docx");
        string m = Touch("m.xlsx");

        CollectedInputFiles result = InputFileCollector.Collect([z, PathOf("folder"), m], _none);

        Assert.Equal([z, inFolder, m], result.Accepted);
    }

    [Theory]
    [InlineData("missing.docx")]
    [InlineData("missing.pdf")]
    [InlineData("no-such-folder")]
    public void Collect_PathThatDoesNotExist_IsIgnoredSilently(string name)
    {
        CollectedInputFiles result = InputFileCollector.Collect([PathOf(name)], _none);

        Assert.Empty(result.Accepted);
        Assert.Empty(result.UnsupportedExtensions);
        Assert.Equal(0, result.UnsupportedCount);
        Assert.Equal(0, result.DuplicateCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\0name.docx")]
    public void Collect_PathThatIsEmptyOrInvalid_IsIgnoredSilently(string path)
    {
        CollectedInputFiles result = InputFileCollector.Collect([path], _none);

        Assert.Empty(result.Accepted);
        Assert.Empty(result.UnsupportedExtensions);
        Assert.Equal(0, result.UnsupportedCount);
    }

    [Fact]
    public void Collect_EmptyInput_GivesAnEmptyResult()
    {
        CollectedInputFiles result = InputFileCollector.Collect([], _none);

        Assert.Empty(result.Accepted);
        Assert.Empty(result.UnsupportedExtensions);
        Assert.Equal(0, result.UnsupportedCount);
        Assert.Equal(0, result.DuplicateCount);
    }

    [Fact]
    public void Collect_SymbolicLinkToAFolder_IsNotFollowed()
    {
        string real = Touch("real", "a.docx");
        string link = PathOf("link");
        try
        {
            Directory.CreateSymbolicLink(link, PathOf("real"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Creating a symbolic link needs a privilege on Windows; without it there is nothing to test.
            return;
        }

        CollectedInputFiles result = InputFileCollector.Collect([_root], _none);

        Assert.Equal([real], result.Accepted);
    }

    [Fact]
    public void Collect_DoesNotChangeTheExistingSet()
    {
        string file = Touch("a.docx");
        var existing = new HashSet<string>(StringComparer.Ordinal) { PathOf("other.docx") };

        _ = InputFileCollector.Collect([file], existing);

        Assert.Equal([PathOf("other.docx")], existing);
    }

    [Fact]
    public void Collect_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => InputFileCollector.Collect(null!, _none));
        Assert.Throws<ArgumentNullException>(() => InputFileCollector.Collect([], null!));
    }
}
