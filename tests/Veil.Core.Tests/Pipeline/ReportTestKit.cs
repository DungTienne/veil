using System.Collections;
using System.Reflection;
using Veil.Core.Detection;
using Veil.Core.Documents;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Veil.Core.Tests.Documents.Docx;
using Veil.Core.Tests.Documents.Xls;
using Veil.Core.Tests.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The texts of a report for tests: every text is its own name, and a location is its type and numbers.</summary>
internal sealed class StubReportText : IReportText
{
    /// <summary>Called for every location formatted, so a test can cancel while the writer runs.</summary>
    public Action? OnFormatLocation { get; init; }

    /// <summary>Replaces the name of a sheet when set.</summary>
    public Func<ReportLabel, string?>? LabelOverride { get; init; }

    public string Label(ReportLabel label) => LabelOverride?.Invoke(label) ?? "L." + label;

    public string Kind(FindingKind kind) => "K:" + kind;

    public string Method(RedactionMethod method) => "M:" + method;

    public string FileType(DocumentType type) => "T:" + type;

    public string FileStatus(FileExportStatus status) => "S:" + status;

    public string FileError(FileErrorCode code) => "E:" + code;

    public string VerificationState(VerificationStatus status) => "V:" + status;

    public string MetadataGroup(MetadataCategory category) => "G:" + category;

    public string RuleError(CustomRuleError reason) => "R:" + reason;

    public string FormatWarning(ReportWarning warning) => $"W:{warning.Kind}:{warning.Subject}:{warning.Count}:{warning.RuleError}";

    public string FormatLocation(Location location)
    {
        OnFormatLocation?.Invoke();
        return location switch
        {
            XlsxLocation xlsx => $"X:{xlsx.SheetName}:{xlsx.CellReference}:{xlsx.Part}",
            DocxLocation docx => $"D:{docx.Part}:{docx.Paragraph}",
            TextLocation text => $"P:{text.SegmentIndex}",
            _ => "?",
        };
    }
}

/// <summary>Files, a scan, an export and a report of them, in a temporary folder. All values are fake.</summary>
internal sealed class ReportFlow : IDisposable
{
    public const string Phone1 = "0912345678";
    public const string Phone2 = "0987654321";
    public const string Email1 = "a.nguyen@example.com";
    public const string Email2 = "tran.b@example.org";
    public const string CitizenId = "001095012345";

    /// <summary>Every original value the fixtures hold; none may be in a report.</summary>
    public static readonly string[] OriginalValues = [Phone1, Phone2, Email1, Email2, CitizenId, "0912345602", "user02@example.com", "0912345699"];

    public ReportFlow()
    {
        Folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-report-" + Guid.NewGuid().ToString("N"))).FullName;
    }

    public string Folder { get; }

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(Folder, recursive: true);

    public string PathOf(string relative)
    {
        string path = Path.Combine(Folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    public string CreateDocx(string relative)
    {
        var builder = new DocxTestFileBuilder();
        builder.Add(
            DocxTestFileBuilder.ParaText($"Liên hệ {Phone1} hoặc {Email1}"),
            DocxTestFileBuilder.ParaText($"CCCD {CitizenId}"),
            DocxTestFileBuilder.ParaText($"Số khác {Phone2}, mail {Email2}"));
        return builder.Save(PathOf(relative));
    }

    // Two sheets that have a header row, and one ("NoHeader") that has none that a column rule could use.
    public string CreateWorkbook(string relative)
    {
        var builder = new XlsxTestFileBuilder();
        XlsxTestFileBuilder.SheetSpec data = builder.AddSheet("Data");
        data.AddRow(1, builder.Shared("A1", "Phone"), builder.Shared("B1", "Địa chỉ liên hệ"));
        data.AddRow(2, builder.Shared("A2", "0912345602"), builder.Shared("B2", "Số 1 Lê Lợi"));
        data.AddRow(3, builder.Shared("A3", "user02@example.com"), builder.Shared("B3", "Số 2 Lê Lợi"));

        XlsxTestFileBuilder.SheetSpec noHeader = builder.AddSheet("No Header");
        noHeader.AddRow(1, builder.Shared("A1", "Địa chỉ"), XlsxTestFileBuilder.Number("B1", "1"));
        noHeader.AddRow(2, builder.Shared("A2", "0912345699"), builder.Shared("B2", "Nội bộ"));
        return builder.Save(PathOf(relative));
    }

    public string CopyXls(string relative, string fixture)
    {
        string path = PathOf(relative);
        File.Copy(XlsFixtures.Path(fixture), path);
        return path;
    }

    public static IDocumentHandler[] Handlers() => [new DocxHandler(), new XlsxHandler(), new XlsHandler()];

    public static ColumnRule AddressColumn() =>
        new("custom.column", "Column", true, new RedactionOptions(RedactionMethod.MaskAll), "Địa chỉ liên hệ");

    public static ExportOptions Options(bool verify = true) =>
        new(OutputFolderMode.SubfolderBesideSource, null, "_cleaned", MetadataOptions.Default, verify, 2);

    /// <summary>Scans the files, approves what <paramref name="approve"/> says (everything by default) and exports them.</summary>
    public static async Task<Run> RunAsync(
        IReadOnlyList<string> paths,
        Profile? profile = null,
        Func<FileScanResult, IReadOnlyList<Finding>>? approve = null,
        TimeProvider? timeProvider = null)
    {
        ScanJob job = await new BatchRunner(Handlers()).ScanAsync(paths, profile ?? PipelineTestData.Default(), new BatchOptions(2), null, null, ct: Token);
        return await ExportAsync(job, approve, timeProvider);
    }

    public static async Task<Run> ExportAsync(ScanJob job, Func<FileScanResult, IReadOnlyList<Finding>>? approve = null, TimeProvider? timeProvider = null)
    {
        var request = new ExportRequest(
            job,
            [.. job.Files.Select(file => new FileExportItem(file, approve is null ? file.Findings : approve(file)))],
            Options());
        ExportResult result = await new ApplyService(Handlers(), new MetadataCleaner()).ExportAsync(request, null, Token);
        return new Run(job, request, result, ReportBuilder.Build(job, request, result, timeProvider));
    }

    public sealed record Run(ScanJob Job, ExportRequest Request, ExportResult Result, JobReport Report);

    /// <summary>Every string held anywhere in the object graph, to prove that a model holds no value.</summary>
    public static List<string> AllStrings(object? root)
    {
        var strings = new List<string>();
        Visit(root, strings, []);
        return strings;
    }

    private static void Visit(object? value, List<string> strings, HashSet<object> visited)
    {
        if (value is null || value is Enum || value.GetType().IsPrimitive || value is DateTimeOffset or TimeSpan or Guid)
        {
            return;
        }

        if (value is string text)
        {
            strings.Add(text);
            return;
        }

        if (!value.GetType().IsValueType && !visited.Add(value))
        {
            return;
        }

        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                Visit(entry.Key, strings, visited);
                Visit(entry.Value, strings, visited);
            }

            return;
        }

        if (value is IEnumerable sequence)
        {
            foreach (object? item in sequence)
            {
                Visit(item, strings, visited);
            }

            return;
        }

        foreach (PropertyInfo property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length == 0)
            {
                Visit(property.GetValue(value), strings, visited);
            }
        }
    }
}
