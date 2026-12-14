using System.Diagnostics;
using System.Globalization;
using Veil.App.Tests.ViewModels.Review;
using Veil.App.ViewModels.Review;
using Veil.Core.Metadata;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.Performance;

/// <summary>
/// Opt-in (<c>VEIL_PERF=1</c>, Release) measurements of the review screen with about 100,000 findings: how long the table takes to
/// build and what the filters, the bulk decision and the export request cost. The findings are made by hand, so no document is read.
/// All values are made up. The bounds are about one and a half times the worst of three runs on the development machine.
/// </summary>
[Collection(PerfSerial.Name)]
public sealed class ReviewPerformanceTests
{
    private const int FindingCount = 100_000;

    // Different values: a third of the findings repeat a value that is somewhere else in the files.
    private const int DistinctValues = 70_000;

    [PerfFact]
    public async Task Load_AboutOneHundredThousandFindings_BuildsTheTableAndFiltersQuicklyAsync()
    {
        FileScanResult[] files = BuildFiles();
        using var harness = new ReviewHarness(files);
        ReviewViewModel review = harness.ViewModel;

        // The table is built off the UI thread; only the swap at its end (Apply) runs on it.
        var (_, load) = await PerfMeter.RunAsync(
            "review load",
            async () =>
            {
                await harness.LoadAsync();
                return review;
            },
            loaded => $"{files.Sum(file => file.Findings.Count):N0} findings in {files.Length} files, {loaded.AllGroups.Count:N0} rows");

        Assert.False(review.IsLoading);
        Assert.Equal(DistinctValues, review.AllGroups.Count);

        // What the user does next: each of these runs on the UI thread, so its time is how long the window is frozen.
        double tile = Time("filter tile (phones)", () => review.SelectTileCommand.Execute(review.Tiles[1]), review);
        await harness.IdleAsync();
        double backToAll = Time("filter tile again (all)", () => review.SelectTileCommand.Execute(review.Tiles[1]), review);
        double search = Time("search 0912", () => review.SearchText = "0912", review);
        await harness.IdleAsync();
        double clearSearch = Time("search cleared", () => review.SearchText = string.Empty, review);
        double file = Time("select one file", () => review.SelectedFile = review.Files[1], review);
        await harness.IdleAsync();
        double allFiles = Time("select all files", () => review.SelectedFile = review.Files[0], review);
        var preview = Stopwatch.StartNew();
        double toggle = Time("skip every row (toggle all)", () => review.ToggleAllFilteredCommand.Execute(null), review);
        await harness.IdleAsync();
        preview.Stop();
        PerfMeter.Report(string.Create(CultureInfo.InvariantCulture, $"[perf] review step 'toggle all' until the preview is idle again: {preview.Elapsed.TotalMilliseconds:F0} ms"));
        double toggleBack = Time("process every row (toggle all)", () => review.ToggleAllFilteredCommand.Execute(null), review);
        await harness.IdleAsync();
        double select = Time("select a row", () => review.SelectedGroup = review.FilteredGroups[0], review);
        await harness.IdleAsync();

        var options = new ExportOptions(OutputFolderMode.Custom, Path.GetTempPath(), "_cleaned", MetadataOptions.Default, Verify: true, 4);
        ExportRequest request = null!;
        double export = Time("build the export request", () => request = review.BuildExportRequest(options, [], []), review);

        Assert.Equal(files.Length, request.Items.Count);
        Assert.Equal(FindingCount, request.Items.Sum(item => item.Approved.Count));

        // UI responsiveness: the table builds in the background; every step the UI thread takes stays far below what the user notices.
        Assert.True(load.Elapsed < TimeSpan.FromSeconds(LoadSeconds), $"The review took {load.Elapsed.TotalSeconds:F1} s to load (bound {LoadSeconds} s).");
        Assert.True(load.PeakManaged < LoadManagedBytes, $"The review took {load.PeakManagedMb:F0} MB of managed memory (bound {LoadManagedBytes / (1024 * 1024)} MB).");
        foreach ((string name, double milliseconds) in new[]
        {
            ("filter tile", tile), ("filter tile again", backToAll), ("search", search), ("search cleared", clearSearch),
            ("select one file", file), ("select all files", allFiles), ("toggle all", toggle), ("toggle all back", toggleBack),
            ("select a row", select), ("build the export request", export),
        })
        {
            Assert.True(milliseconds < StepMilliseconds, $"{name} took {milliseconds:F0} ms (bound {StepMilliseconds} ms).");
        }
    }

    // The bounds, from the numbers measured on 2026-12-14 (Release, 16 logical processors, 32 GB): load 0.6 s and 160 MB of managed
    // memory; the filters take 2 to 8 ms, deciding every row 50 ms.
    private const int LoadSeconds = 1;
    private const long LoadManagedBytes = 250L * 1024 * 1024;
    private const int StepMilliseconds = 100;

    private static double Time(string name, Action action, ReviewViewModel review)
    {
        var watch = Stopwatch.StartNew();
        action();
        watch.Stop();
        PerfMeter.Report(string.Create(CultureInfo.InvariantCulture, $"[perf] review step '{name}': {watch.Elapsed.TotalMilliseconds:F0} ms ({review.FilteredGroups.Count:N0} rows shown)"));
        return watch.Elapsed.TotalMilliseconds;
    }

    // Four files: two workbooks of several sheets, a document and one more workbook. The kinds: 40% phones, 30% emails,
    // 20% citizen ids and 10% old ids (medium confidence), every one with a few words around it.
    private static FileScanResult[] BuildFiles()
    {
        (string Name, string[] Sheets, int Share)[] plan =
        [
            ("khach-hang-2024.xlsx", ["Hà Nội", "Hồ Chí Minh", "Đà Nẵng", "Hải Phòng", "Cần Thơ"], 40_000),
            ("danh-sach-nhan-su.xlsx", ["Tháng 1", "Tháng 2", "Tháng 3"], 30_000),
            ("bien-ban.docx", [], 20_000),
            ("ho-so.xlsx", ["Sheet1", "Sheet2"], 10_000),
        ];

        var results = new FileScanResult[plan.Length];
        int next = 0;
        for (int f = 0; f < plan.Length; f++)
        {
            (string name, string[] sheets, int share) = plan[f];
            var findings = new List<Finding>(share);
            for (int i = 0; i < share; i++, next++)
            {
                (FindingKind kind, string value, Confidence confidence) = ValueOf(next % DistinctValues, next);
                string before = (next % 3) switch { 0 => "SĐT:", 1 => "Liên hệ", _ => string.Empty };
                string after = next % 5 == 0 ? "(đã xác nhận)" : string.Empty;
                if (sheets.Length == 0)
                {
                    findings.Add(ReviewTestData.Paragraph(name, i + 1, kind, value, confidence, before, after));
                    continue;
                }

                int sheet = i % sheets.Length;
                string cell = string.Create(CultureInfo.InvariantCulture, $"{(char)('A' + (i % 4))}{(i / sheets.Length) + 2}");
                findings.Add(ReviewTestData.Cell(name, sheets[sheet], cell, kind, value, confidence, before: before, after: after, sheetIndex: sheet));
            }

            results[f] = ReviewTestData.File(name, findings, sheets);
        }

        return results;
    }

    // The value of the distinct value number v, written in one of two spellings when it is a phone.
    private static (FindingKind Kind, string Value, Confidence Confidence) ValueOf(int v, int occurrence)
    {
        long n = v;
        switch (v % 10)
        {
            case < 4:
                string digits = "09" + ((n * 7919) % 100_000_000).ToString("D8", CultureInfo.InvariantCulture);
                string phone = occurrence % 7 == 0 && v % 4 == 0 ? $"{digits[..4]} {digits[4..7]} {digits[7..]}" : digits;
                return (FindingKind.Phone, phone, Confidence.High);
            case < 7:
                return (FindingKind.Email, string.Create(CultureInfo.InvariantCulture, $"nguoi.dung{n}@example.com"), Confidence.High);
            case < 9:
                return (FindingKind.CitizenId, "001" + "0" + "90" + ((n * 104_729) % 1_000_000).ToString("D6", CultureInfo.InvariantCulture), Confidence.High);
            default:
                return (FindingKind.LegacyId, ((n * 15_485_863) % 1_000_000_000).ToString("D9", CultureInfo.InvariantCulture), Confidence.Medium);
        }
    }
}
