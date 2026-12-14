using Veil.Core.Documents;
using Veil.Core.Documents.Xls;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>Builds scan results by hand for the review tests: the review needs findings, not documents. All values are made up.</summary>
internal static class ReviewTestData
{
    public const string PhoneRule = "builtin.phone";
    public const string EmailRule = "builtin.email";
    public const string CitizenIdRule = "builtin.citizen-id";
    public const string LegacyIdRule = "builtin.legacy-id";
    public const string CustomRule = "custom.1";

    private static readonly string _folder = Path.Combine(Path.GetTempPath(), "veil-review-tests");

    /// <summary>The default rules plus a keyword rule <see cref="CustomRule"/> named "Tên KH lớn" that makes pseudonyms.</summary>
    public static Profile Profile(params AllowlistEntry[] allowlist) =>
        DefaultProfile.Create("Test") with
        {
            Rules = [.. DefaultProfile.Create("x").Rules, PasteTextTestData.KeywordPseudonymRule(CustomRule, "Tên KH lớn", "Minh Phát")],
            Allowlist = [.. allowlist],
        };

    /// <summary>The full path of a file name used by the tests (the file does not exist).</summary>
    public static string PathOf(string name) => Path.GetFullPath(Path.Combine(_folder, name));

    /// <summary>The id of the rule that finds a kind.</summary>
    public static string RuleOf(FindingKind kind) => kind switch
    {
        FindingKind.Phone => PhoneRule,
        FindingKind.Email => EmailRule,
        FindingKind.CitizenId => CitizenIdRule,
        FindingKind.LegacyId => LegacyIdRule,
        _ => CustomRule,
    };

    /// <summary>A finding in a cell of a sheet.</summary>
    public static Finding Cell(
        string file,
        string sheet,
        string cell,
        FindingKind kind,
        string value,
        Confidence confidence = Confidence.High,
        string? ruleId = null,
        FindingEvidence evidence = FindingEvidence.Format,
        string before = "",
        string after = "",
        int sheetIndex = 0) =>
        new(new XlsxLocation(PathOf(file), sheetIndex, sheet, XlsxPart.Cell, cell), 0, value.Length, kind, value, confidence, ruleId ?? RuleOf(kind))
        {
            Evidence = evidence,
            Context = new FindingContext(before, after),
        };

    /// <summary>A finding in a paragraph of the body of a Word document.</summary>
    public static Finding Paragraph(
        string file,
        int paragraph,
        FindingKind kind,
        string value,
        Confidence confidence = Confidence.High,
        string before = "",
        string after = "") =>
        new(new DocxLocation(PathOf(file), DocxPart.Body, 0, paragraph), 0, value.Length, kind, value, confidence, RuleOf(kind))
        {
            Evidence = FindingEvidence.Format,
            Context = new FindingContext(before, after),
        };

    /// <summary>A scanned file with findings; it has a source, so the export and the preview take it.</summary>
    public static FileScanResult File(
        string name,
        IReadOnlyList<Finding> findings,
        string[]? sheets = null,
        int allowed = 0,
        XlsLostContent? xlsLost = null,
        string[]? sheetsWithoutHeader = null)
    {
        string path = PathOf(name);
        var counts = new Dictionary<FindingKind, int>();
        foreach (Finding finding in findings)
        {
            counts[finding.Kind] = counts.GetValueOrDefault(finding.Kind) + 1;
        }

        return new FileScanResult(
            path,
            DocumentSource.FromFile(path),
            Stamp: null,
            FileScanState.Scanned,
            Error: null,
            findings,
            allowed,
            sheets ?? [],
            sheetsWithoutHeader ?? [],
            xlsLost,
            counts,
            TimeSpan.Zero);
    }

    /// <summary>
    /// Two files: a workbook "a.xlsx" with sheets KH_HaNoi and KH_HCM and a document "b.docx". Six values: the phone
    /// "0912 345 678" (4 places in both files, two spellings), the email "ha@example.com" (3 places), a citizen id, a legacy id
    /// (medium confidence), a custom value, and the phone "0987654321" (medium confidence, only in the document).
    /// </summary>
    public static FileScanResult[] SampleFiles() =>
    [
        File(
            "a.xlsx",
            [
                Cell("a.xlsx", "KH_HaNoi", "A1", FindingKind.Phone, "0912 345 678", before: "SĐT:", after: "Nguyễn Thu Hà"),
                Cell("a.xlsx", "KH_HaNoi", "A2", FindingKind.Phone, "0912345678"),
                Cell("a.xlsx", "KH_HCM", "A1", FindingKind.Phone, "0912 345 678", sheetIndex: 1),
                Cell("a.xlsx", "KH_HaNoi", "B1", FindingKind.Email, "ha@example.com"),
                Cell("a.xlsx", "KH_HaNoi", "B2", FindingKind.Email, "HA@example.com"),
                Cell("a.xlsx", "KH_HaNoi", "C1", FindingKind.CitizenId, "001095012345"),
                Cell("a.xlsx", "KH_HCM", "C1", FindingKind.LegacyId, "025631478", Confidence.Medium, sheetIndex: 1),
                Cell("a.xlsx", "KH_HCM", "D1", FindingKind.Custom, "Minh Phát", evidence: FindingEvidence.CustomRule, sheetIndex: 1),
            ],
            sheets: ["KH_HaNoi", "KH_HCM"]),
        File(
            "b.docx",
            [
                Paragraph("b.docx", 3, FindingKind.Phone, "0912 345 678", before: "liên hệ bà Hà, SĐT:", after: "để xác nhận"),
                Paragraph("b.docx", 1, FindingKind.Email, "ha@example.com"),
                Paragraph("b.docx", 5, FindingKind.Phone, "0987654321", Confidence.Medium),
            ]),
    ];
}
