using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

/// <summary>The reason (<see cref="FindingEvidence"/>) every detector gives for a finding. All values are fake.</summary>
public sealed class FindingEvidenceTests
{
    private static Finding Single(IDetector detector, TextSegment segment) => Assert.Single(detector.Detect(segment));

    private static PhoneDetector Phone() => new(DetectionTestData.Rule(FindingKind.Phone));

    private static CitizenIdDetector CitizenId() => new(DetectionTestData.Rule(FindingKind.CitizenId));

    private static LegacyIdDetector LegacyId() => new(DetectionTestData.Rule(FindingKind.LegacyId));

    [Fact]
    public void Detect_MobileWithoutKeyword_IsFormatOnly()
    {
        Finding finding = Single(Phone(), DetectionTestData.Segment("gọi 0912 345 678 nhé"));

        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Fact]
    public void Detect_MobileWithKeywordInText_IsFormatAndContextKeyword()
    {
        Finding finding = Single(Phone(), DetectionTestData.Segment("SĐT: 0912 345 678"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_MobileWithKeywordInHeader_IsFormatAndColumnHeader()
    {
        Finding finding = Single(Phone(), DetectionTestData.SheetSegment("0912345678", "Số điện thoại"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Fact]
    public void Detect_KeywordInTextAndHeader_ReportsTheTextFirst()
    {
        Finding finding = Single(Phone(), DetectionTestData.SheetSegment("SĐT 0912345678", "Số điện thoại"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("024 3999 8888", null, FindingEvidence.Format, Confidence.Medium)]
    [InlineData("Tel 024 3999 8888", null, FindingEvidence.Format | FindingEvidence.ContextKeyword, Confidence.High)]
    [InlineData("024 3999 8888", "Điện thoại bàn", FindingEvidence.Format | FindingEvidence.ColumnHeader, Confidence.High)]
    [InlineData("1900 6868", null, FindingEvidence.Format, Confidence.Medium)]
    [InlineData("hotline 1900 6868", null, FindingEvidence.Format | FindingEvidence.ContextKeyword, Confidence.High)]
    public void Detect_LandlineAndHotline_EvidenceFollowsTheConfidence(string text, string? context, FindingEvidence expected, Confidence confidence)
    {
        Finding finding = Single(Phone(), DetectionTestData.Segment(text, context));

        Assert.Equal(expected, finding.Evidence);
        Assert.Equal(confidence, finding.Confidence);
    }

    [Fact]
    public void Detect_BareNineDigitMobileWithPhoneHeader_IsFormatAndColumnHeader()
    {
        Finding finding = Single(Phone(), DetectionTestData.SheetSegment("912345678", "Điện thoại"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_BareNineDigitMobileWithoutKeyword_IsFormatOnly()
    {
        Finding finding = Single(Phone(), DetectionTestData.SheetSegment("912345678"));

        Assert.Equal(FindingEvidence.Format, finding.Evidence);
        Assert.Equal(Confidence.Medium, finding.Confidence);
    }

    [Theory]
    [InlineData("001095012345", null, FindingEvidence.Format)]
    [InlineData("CCCD 001095012345", null, FindingEvidence.Format | FindingEvidence.ContextKeyword)]
    [InlineData("001095012345", "Số CCCD", FindingEvidence.Format | FindingEvidence.ColumnHeader)]
    public void Detect_CitizenId_EvidenceTellsWhereTheKeywordIs(string text, string? context, FindingEvidence expected)
    {
        Finding finding = Single(CitizenId(), DetectionTestData.Segment(text, context));

        Assert.Equal(expected, finding.Evidence);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Theory]
    [InlineData("123456789", null, FindingEvidence.Format, Confidence.Medium)]
    [InlineData("CMND 123456789", null, FindingEvidence.Format | FindingEvidence.ContextKeyword, Confidence.High)]
    [InlineData("123456789", "Số CMND", FindingEvidence.Format | FindingEvidence.ColumnHeader, Confidence.High)]
    [InlineData("123456789", "Số CCCD", FindingEvidence.Format | FindingEvidence.ColumnHeader, Confidence.High)]
    [InlineData("CCCD cũ 123456789", null, FindingEvidence.Format | FindingEvidence.ContextKeyword, Confidence.High)]
    public void Detect_LegacyId_EvidenceFollowsTheConfidence(string text, string? context, FindingEvidence expected, Confidence confidence)
    {
        Finding finding = Single(LegacyId(), DetectionTestData.Segment(text, context));

        Assert.Equal(expected, finding.Evidence);
        Assert.Equal(confidence, finding.Confidence);
    }

    [Fact]
    public void Detect_Email_IsFormatOnly()
    {
        Finding finding = Single(new EmailDetector(DetectionTestData.Rule(FindingKind.Email)), DetectionTestData.Segment("mail an@example.com"));

        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Fact]
    public void Detect_KeywordRule_IsCustomRule()
    {
        var detector = new KeywordDetector(DetectionTestData.Keywords(["Minh Phát"]));

        Assert.Equal(FindingEvidence.CustomRule, Single(detector, DetectionTestData.Segment("Công ty Minh Phát")).Evidence);
    }

    [Fact]
    public void Detect_PatternRule_IsCustomRule()
    {
        var detector = new PatternDetector(DetectionTestData.Pattern(@"HD-\d{4}", isRegex: true));

        Assert.Equal(FindingEvidence.CustomRule, Single(detector, DetectionTestData.Segment("Hợp đồng HD-1234")).Evidence);
    }

    [Fact]
    public void Detect_LabelRule_IsCustomRule()
    {
        var detector = new LabelDetector(DetectionTestData.Labels(["Họ tên"]));

        Assert.Equal(FindingEvidence.CustomRule, Single(detector, DetectionTestData.Segment("Họ tên: Nguyễn Văn An")).Evidence);
    }

    [Fact]
    public void Detect_ColumnRule_IsCustomRuleAndColumnHeader()
    {
        var detector = new ColumnDetector(DetectionTestData.Column("Địa chỉ"));

        Finding finding = Single(detector, DetectionTestData.SheetSegment("Số 1 Lê Lợi", "Địa chỉ"));

        Assert.Equal(FindingEvidence.CustomRule | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Fact]
    public void Detect_RowConditionRule_IsCustomRuleAndColumnHeader()
    {
        RowCell[] row = [new("Họ tên", "Nguyễn Văn An"), new("Phân loại", "Nội bộ")];
        var detector = new RowConditionDetector(DetectionTestData.RowCondition("Phân loại", "Nội bộ"));

        Finding finding = Single(detector, DetectionTestData.SheetSegment("Nguyễn Văn An", "Họ tên", row));

        Assert.Equal(FindingEvidence.CustomRule | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Fact]
    public void Detect_AnyDetector_DoesNotAttachContext()
    {
        Finding finding = Single(Phone(), DetectionTestData.Segment("SĐT 0912345678 và nữa"));

        Assert.Null(finding.Context);
    }
}
