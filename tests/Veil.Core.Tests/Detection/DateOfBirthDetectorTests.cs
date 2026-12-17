using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class DateOfBirthDetectorTests
{
    private readonly DateOfBirthDetector _detector = new(
        DetectionTestData.Rule(FindingKind.DateOfBirth),
        new DetectionTestData.FixedTimeProvider(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero)));

    private Finding[] Detect(string text, string? context = null) =>
        [.. _detector.Detect(DetectionTestData.Segment(text, context))];

    [Theory]
    [InlineData("05/03/1990")]
    [InlineData("5/3/1990")]
    [InlineData("05-03-1990")]
    [InlineData("5-3-1990")]
    [InlineData("05.03.1990")]
    [InlineData("1990-03-05")]
    [InlineData("1990/3/5")]
    [InlineData("05 tháng 3 năm 1990")]
    [InlineData("5 Tháng 03 Năm 1990")]
    [InlineData("05 THÁNG 3 NĂM 1990")]
    [InlineData("05 thang 3 nam 1990")]
    public void Detect_DateAfterKeyword_ReturnsHigh(string date)
    {
        var finding = Assert.Single(Detect($"Ngày sinh: {date}."));

        Assert.Equal(FindingKind.DateOfBirth, finding.Kind);
        Assert.Equal(date, finding.Value);
        Assert.Equal(11, finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.DateOfBirth", finding.RuleId);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Ngày sinh: ")]
    [InlineData("Sinh ngày ")]
    [InlineData("Ngày tháng năm sinh: ")]
    [InlineData("NS: ")]
    [InlineData("DOB ")]
    [InlineData("Date of birth: ")]
    [InlineData("Birthday ")]
    [InlineData("Năm sinh: ")]
    public void Detect_EachKeyword_ReturnsTheDate(string prefix)
    {
        var finding = Assert.Single(Detect($"{prefix}05/03/1990"));

        Assert.Equal("05/03/1990", finding.Value);
        Assert.Equal(prefix.Length, finding.Start);
    }

    [Fact]
    public void Detect_WrittenDateAfterBornOnKeyword_StartsAtTheDayNumber()
    {
        var finding = Assert.Single(Detect("Ông A sinh ngày 05 tháng 3 năm 1990 tại Hà Nội"));

        Assert.Equal("05 tháng 3 năm 1990", finding.Value);
        Assert.Equal("Ông A sinh ngày ".Length, finding.Start);
    }

    [Fact]
    public void Detect_WrittenDateWithLeadingDayWord_ExcludesTheWord()
    {
        var finding = Assert.Single(Detect("Ngày sinh: ngày 05 tháng 3 năm 1990"));

        Assert.Equal("05 tháng 3 năm 1990", finding.Value);
    }

    [Theory]
    [InlineData("Ngày sinh")]
    [InlineData("Năm sinh")]
    [InlineData("DOB")]
    public void Detect_KeywordInColumnHeader_ReturnsHigh(string header)
    {
        var finding = Assert.Single(Detect("05/03/1990", context: header));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("Ngày ký: 05/03/2024")]
    [InlineData("05/03/1990")]
    [InlineData("Ngày 05 tháng 3 năm 1990")]
    [InlineData("Hợp đồng ký ngày 1990-03-05")]
    public void Detect_DateWithoutKeyword_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
        Assert.Empty(Detect(text, context: "Ngày ký"));
    }

    [Theory]
    [InlineData("31/02/1990")] // No such day
    [InlineData("30/02/1990")]
    [InlineData("29/02/1991")] // Not a leap year
    [InlineData("00/03/1990")]
    [InlineData("05/13/1990")]
    [InlineData("05/00/1990")]
    [InlineData("05/03/1899")] // Before 1900
    [InlineData("05/03/2027")] // In the future
    [InlineData("18/12/2026")] // Tomorrow
    [InlineData("2027-01-01")]
    [InlineData("05/03/90")] // Two digit year
    [InlineData("05/03-1990")] // Mixed separators
    [InlineData("05.03/1990")]
    [InlineData("005/03/1990")]
    [InlineData("05/03/19900")]
    [InlineData("105/03/1990")]
    [InlineData("1/2/3/1990")] // A chain of numbers
    [InlineData("05/03/1990/12")]
    [InlineData("05 tháng 13 năm 1990")]
    [InlineData("05 ngày 3 năm 1990")] // Wrong words
    [InlineData("05 tháng 3 tuổi 1990")]
    public void Detect_KeywordButNotARealDate_ReturnsNothing(string date)
    {
        Assert.Empty(Detect($"Ngày sinh: {date}"));
    }

    [Fact]
    public void Detect_Today_IsNotInTheFuture()
    {
        Assert.Single(Detect("Ngày sinh: 17/12/2026"));
        Assert.Single(Detect("Ngày sinh: 01/01/1900"));
    }

    [Theory]
    [InlineData("Năm sinh: 1990", "1990")]
    [InlineData("năm sinh 2005.", "2005")]
    [InlineData("Năm sinh (1985)", "1985")]
    public void Detect_BareYearAfterBirthYearKeyword_ReturnsTheYear(string text, string year)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(year, finding.Value);
        Assert.Equal(text.IndexOf(year, StringComparison.Ordinal), finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Detect_BareYearInBirthYearColumn_ReturnsTheYear()
    {
        var finding = Assert.Single(Detect("1990", context: "Năm sinh"));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence);
    }

    [Theory]
    [InlineData("Ngày sinh: 1990")] // Only the birth year keyword allows a bare year
    [InlineData("NS 1990")]
    [InlineData("DOB 1990")]
    [InlineData("1990")]
    [InlineData("Năm 1990")]
    [InlineData("Năm sinh: 1899")]
    [InlineData("Năm sinh: 2027")]
    [InlineData("Năm sinh: 19900")]
    [InlineData("Năm sinh: 12/1990")]
    [InlineData("Năm sinh: 1990/12")]
    [InlineData("Năm sinh: 1990A")]
    public void Detect_BareYearWithoutBirthYearKeyword_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_BareYearInDateOfBirthColumn_ReturnsNothing()
    {
        Assert.Empty(Detect("1990", context: "Ngày sinh"));
    }

    [Fact]
    public void Detect_CurrentYearAsBirthYear_IsAccepted()
    {
        Assert.Single(Detect("Năm sinh: 2026"));
    }

    [Fact]
    public void Detect_SeveralDates_OnlyTheOnesWithAKeywordInReach()
    {
        var findings = Detect("Ngày sinh 05/03/1990; ngày ký hợp đồng ở Hà Nội thành phố lớn nhất nước ta 10/01/2024; DOB: 12/12/2000");

        Assert.Equal(["05/03/1990", "12/12/2000"], findings.Select(finding => finding.Value));
    }

    [Fact]
    public void Detect_IsBirthDateHeader_RecognisesBirthColumnsOnly()
    {
        Assert.True(DateOfBirthDetector.IsBirthDateHeader("Ngày sinh"));
        Assert.True(DateOfBirthDetector.IsBirthDateHeader("Năm sinh"));
        Assert.True(DateOfBirthDetector.IsBirthDateHeader("Date of birth"));
        Assert.False(DateOfBirthDetector.IsBirthDateHeader("Ngày ký"));
        Assert.False(DateOfBirthDetector.IsBirthDateHeader(string.Empty));
        Assert.False(DateOfBirthDetector.IsBirthDateHeader(null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ngày sinh")]
    [InlineData("123")]
    public void Detect_NoDigitsOrTooShort_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_DefaultClock_IsTheSystemClock()
    {
        var detector = new DateOfBirthDetector(DetectionTestData.Rule(FindingKind.DateOfBirth));

        Assert.Single(detector.Detect(DetectionTestData.Segment("Ngày sinh: 05/03/1990")));
        Assert.Empty(detector.Detect(DetectionTestData.Segment("Ngày sinh: 05/03/2999")));
    }

    [Fact]
    public void Detect_WrongRuleKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new DateOfBirthDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new DateOfBirthDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
