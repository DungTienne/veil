using Veil.Core.Detection;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Tests.Detection;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

public sealed class ScannerTests
{
    private const string MockupLine =
        "1. Chị Nguyễn Thu Hà - SĐT 0912 345 678, email nguyen.thu.ha@gmail.com. Khách cũ của Công ty TNHH Minh Phát, cần xác minh lại CCCD 001095012345.";

    [Fact]
    public void Scan_DefaultProfileOnMockupLine_FindsPhoneEmailAndCitizenId()
    {
        var scanner = new Scanner(PipelineTestData.MockupProfile());

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment(MockupLine, line: 2));

        Assert.Empty(scan.Allowed);
        Assert.Collection(
            scan.Findings,
            phone =>
            {
                Assert.Equal((FindingKind.Phone, "0912 345 678"), (phone.Kind, phone.Value));
                Assert.Equal(new TextLocation("text", 2), phone.Location);
            },
            email => Assert.Equal((FindingKind.Email, "nguyen.thu.ha@gmail.com"), (email.Kind, email.Value)),
            id => Assert.Equal((FindingKind.CitizenId, "001095012345"), (id.Kind, id.Value)));
        Assert.Equal(scan.Findings.OrderBy(finding => finding.Start), scan.Findings);
    }

    [Fact]
    public void Scan_AllowlistedHotline_IsReturnedInAllowedOnly()
    {
        var scanner = new Scanner(PipelineTestData.MockupProfile());

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("Nếu khách hỏi thì cho số tổng đài 1900 6868 nhé."));

        Assert.Empty(scan.Findings);
        var allowed = Assert.Single(scan.Allowed);
        Assert.Equal("1900 6868", allowed.Value);
    }

    [Fact]
    public void Scan_HotlineWithoutAllowlist_IsReported()
    {
        var scanner = new Scanner(PipelineTestData.Default());

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("số tổng đài 1900 6868 nhé."));

        Assert.Equal("1900 6868", Assert.Single(scan.Findings).Value);
        Assert.Empty(scan.Allowed);
    }

    [Fact]
    public void Scan_AllowedAndRedactedValuesInOneLine_AreSeparated()
    {
        var scanner = new Scanner(PipelineTestData.MockupProfile());

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("gọi 1900 6868 hoặc 0912 345 678"));

        Assert.Equal("0912 345 678", Assert.Single(scan.Findings).Value);
        Assert.Equal("1900 6868", Assert.Single(scan.Allowed).Value);
    }

    [Fact]
    public void Scan_ValueGeneratedByVeil_IsSkipped()
    {
        var scanner = new Scanner(PipelineTestData.Default());

        SegmentScan scan = scanner.Scan(
            PipelineTestData.Segment("0912 345 678 và 0987 654 321"),
            value => value == "0912 345 678");

        Assert.Equal("0987 654 321", Assert.Single(scan.Findings).Value);
    }

    [Fact]
    public void Scan_DisabledBuiltInRule_FindsNothingForIt()
    {
        var profile = PipelineTestData.OnlyRules(
            DetectionTestData.Rule(FindingKind.Phone, enabled: false),
            DetectionTestData.Rule(FindingKind.Email));
        var scanner = new Scanner(profile);

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("0912 345 678 a@b.vn"));

        Assert.Equal(FindingKind.Email, Assert.Single(scan.Findings).Kind);
    }

    [Fact]
    public void Scan_DisabledCustomRule_FindsNothingForIt()
    {
        var profile = PipelineTestData.OnlyRules(DetectionTestData.Keywords(["Minh Phát"], enabled: false));
        var scanner = new Scanner(profile);

        Assert.Empty(scanner.Scan(PipelineTestData.Segment("Công ty Minh Phát")).Findings);
        Assert.Empty(scanner.InvalidRules);
    }

    [Fact]
    public void Scan_CustomKeywordRule_IsMergedWithBuiltInResults()
    {
        var profile = PipelineTestData.WithRules([DetectionTestData.Keywords(["Minh Phát"], id: "kw")]);
        var scanner = new Scanner(profile);

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("Công ty Minh Phát: 0912 345 678"));

        Assert.Collection(
            scan.Findings,
            keyword => Assert.Equal(("kw", "Minh Phát"), (keyword.RuleId, keyword.Value)),
            phone => Assert.Equal(FindingKind.Phone, phone.Kind));
    }

    [Fact]
    public void Scan_InvalidRule_IsReportedByIdAndTheOthersStillRun()
    {
        var profile = PipelineTestData.WithRules(
        [
            DetectionTestData.Pattern("(broken", isRegex: true, id: "bad-regex"),
            DetectionTestData.Keywords(["Minh Phát"], id: "kw"),
        ]);
        var scanner = new Scanner(profile);

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("Minh Phát 0912 345 678"));

        var invalid = Assert.Single(scanner.InvalidRules);
        Assert.Equal(new InvalidRule("bad-regex", CustomRuleError.InvalidRegex), invalid);
        Assert.Equal(2, scan.Findings.Count);
    }

    [Fact]
    public void Scan_RegexThatTimesOut_IsReportedByRuleId()
    {
        var profile = PipelineTestData.WithRules(
        [
            DetectionTestData.Keywords(["abc"], id: "kw"),
            DetectionTestData.Pattern("(a+)+$", isRegex: true, id: "slow"),
        ]);
        var scanner = new Scanner(profile, regexTimeout: TimeSpan.FromMilliseconds(1));
        Assert.Empty(scanner.TimedOutRuleIds);

        scanner.Scan(PipelineTestData.Segment(new string('a', 60) + "!"));

        Assert.Equal(["slow"], scanner.TimedOutRuleIds);
    }

    [Fact]
    public void Scan_TimeoutSnapshot_ReportsOnlyNewTimeouts()
    {
        var profile = PipelineTestData.WithRules([DetectionTestData.Pattern("(a+)+$", isRegex: true, id: "slow")]);
        var scanner = new Scanner(profile, regexTimeout: TimeSpan.FromMilliseconds(1));
        scanner.Scan(PipelineTestData.Segment(new string('a', 60) + "!"));
        int[] snapshot = scanner.SnapshotTimeouts();

        scanner.Scan(PipelineTestData.Segment("fine"));
        Assert.Empty(scanner.TimedOutRuleIdsSince(snapshot));

        scanner.Scan(PipelineTestData.Segment(new string('a', 60) + "!"));
        Assert.Equal(["slow"], scanner.TimedOutRuleIdsSince(snapshot));
        Assert.Equal(["slow"], scanner.TimedOutRuleIds);
    }

    [Fact]
    public void Scan_LabelThatCoversPhoneAndEmail_LeavesOneFinding()
    {
        var label = DetectionTestData.Labels(["Liên hệ"], id: "label");
        var scanner = new Scanner(PipelineTestData.WithRules([label]));

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("Liên hệ: 0912 345 678, a.b@gmail.com"));

        var finding = Assert.Single(scan.Findings);
        Assert.Equal(("label", FindingKind.Custom), (finding.RuleId, finding.Kind));
        Assert.Equal("0912 345 678, a.b@gmail.com", finding.Value);
    }

    [Fact]
    public void Scan_AllowedNumberInsideALongerFinding_IsRedactedWithItAndNotReportedAsAllowed()
    {
        var label = DetectionTestData.Labels(["Hotline"], id: "label");
        var scanner = new Scanner(PipelineTestData.WithRules([label], new AllowlistEntry("1900 6868")));

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("Hotline: 1900 6868 ext 5"));

        Assert.Equal("1900 6868 ext 5", Assert.Single(scan.Findings).Value);
        Assert.Empty(scan.Allowed);
    }

    [Fact]
    public void Scan_FindingInsideAnAllowedNumber_IsDropped()
    {
        var keyword = DetectionTestData.Keywords(["6868"], wholeWord: false, id: "kw");
        var scanner = new Scanner(PipelineTestData.WithRules([keyword], new AllowlistEntry("1900 6868")));

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("số 1900 6868 nhé"));

        Assert.Empty(scan.Findings);
        Assert.Equal("1900 6868", Assert.Single(scan.Allowed).Value);
    }

    [Fact]
    public void Scan_ColumnRuleCoveringAPhoneCell_WinsOverTheBuiltInPhone()
    {
        var column = DetectionTestData.Column("Liên hệ", id: "col");
        var scanner = new Scanner(PipelineTestData.WithRules([column]));

        SegmentScan scan = scanner.Scan(DetectionTestData.SheetSegment(" 0912 345 678 ext 5 ", context: "Liên hệ"));

        var finding = Assert.Single(scan.Findings);
        Assert.Equal(("col", FindingKind.Custom, "0912 345 678 ext 5"), (finding.RuleId, finding.Kind, finding.Value));
    }

    [Fact]
    public void Scan_RowConditionRule_CoversEveryCellOfTheSelectedRowOnly()
    {
        var rule = DetectionTestData.RowCondition("Phân loại", "Nội bộ", id: "row");
        var scanner = new Scanner(PipelineTestData.OnlyRules(rule));
        RowCell[] selected = [new("Họ tên", "An"), new("Phân loại", "Nội bộ")];
        RowCell[] other = [new("Họ tên", "Bình"), new("Phân loại", "Công khai")];

        Assert.Equal("An", Assert.Single(scanner.Scan(DetectionTestData.SheetSegment("An", "Họ tên", selected)).Findings).Value);
        Assert.Equal("Nội bộ", Assert.Single(scanner.Scan(DetectionTestData.SheetSegment("Nội bộ", "Phân loại", selected)).Findings).Value);
        Assert.Empty(scanner.Scan(DetectionTestData.SheetSegment("Bình", "Họ tên", other)).Findings);
    }

    [Fact]
    public void Scan_ColumnRuleValueOnTheAllowlist_IsReturnedAsAllowed()
    {
        var column = DetectionTestData.Column("Hotline", id: "col");
        var scanner = new Scanner(PipelineTestData.OnlyRules(column) with { Allowlist = [new AllowlistEntry("1900 6868")] });

        SegmentScan scan = scanner.Scan(DetectionTestData.SheetSegment("1900 6868", context: "Hotline"));

        Assert.Empty(scan.Findings);
        Assert.Equal("1900 6868", Assert.Single(scan.Allowed).Value);
    }

    [Fact]
    public void Scan_InvalidColumnAndRowConditionRules_AreReported()
    {
        var profile = PipelineTestData.OnlyRules(
            DetectionTestData.Column("", id: "col"),
            DetectionTestData.RowCondition("Loại", "", id: "row"));
        var scanner = new Scanner(profile);

        Assert.Equal(
            [new InvalidRule("col", CustomRuleError.NoColumnHeader), new InvalidRule("row", CustomRuleError.NoConditionValue)],
            scanner.InvalidRules);
    }

    [Fact]
    public void Scan_EmptySegment_ReturnsEmpty()
    {
        var scanner = new Scanner(PipelineTestData.Default());

        Assert.Same(SegmentScan.Empty, scanner.Scan(PipelineTestData.Segment(string.Empty)));
    }

    [Fact]
    public void Scan_NothingFound_ReturnsEmpty()
    {
        var scanner = new Scanner(PipelineTestData.Default());

        SegmentScan scan = scanner.Scan(PipelineTestData.Segment("Xin chào các bạn"));

        Assert.Empty(scan.Findings);
        Assert.Empty(scan.Allowed);
    }

    [Fact]
    public void Scan_Parallel_IsThreadSafe()
    {
        var scanner = new Scanner(PipelineTestData.MockupProfile());

        var counts = Enumerable.Range(0, 200).AsParallel().Select(i => scanner.Scan(PipelineTestData.Segment(MockupLine, i)).Findings.Count).ToArray();

        Assert.All(counts, count => Assert.Equal(3, count));
    }

    [Fact]
    public void Constructor_NullProfile_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new Scanner(null!));
    }

    [Fact]
    public void Scan_NullSegment_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new Scanner(PipelineTestData.Default()).Scan(null!));
    }
}
