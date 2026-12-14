using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;
using static Veil.App.Tests.ViewModels.Review.ReviewTestData;

namespace Veil.App.Tests.ViewModels.Review;

/// <summary>Grouping of the findings of a batch by value: spellings, order, places, reasons.</summary>
public sealed class ReviewSessionTests
{
    private static ReviewSession Build(IReadOnlyList<FileScanResult> files) => ReviewSession.Build(files, TestContext.Current.CancellationToken);

    [Fact]
    public void Build_SpellingsOfOneNumber_AreOneGroupWithTheMostFrequentSpellingShown()
    {
        FileScanResult file = File(
            "a.xlsx",
            [
                Cell("a.xlsx", "S1", "A1", FindingKind.Phone, "0912 345 678"),
                Cell("a.xlsx", "S1", "A2", FindingKind.Phone, "+84912345678"),
                Cell("a.xlsx", "S1", "A3", FindingKind.Phone, "0912 345 678"),
                Cell("a.xlsx", "S1", "A4", FindingKind.Phone, "912345678", Confidence.Medium),
            ]);

        ReviewSession session = Build([file]);

        ValueGroup group = Assert.Single(session.Groups);
        Assert.Equal("0912 345 678", group.DisplayValue);
        Assert.Equal(["+84912345678", "912345678"], group.OtherSpellings);
        Assert.Equal(4, group.Count);
        Assert.Equal(Confidence.High, group.Confidence);
        Assert.Equal(4, session.FindingCount);
    }

    [Fact]
    public void Build_SpellingsSeenEquallyOften_ShowsTheFirstSeen()
    {
        FileScanResult file = File(
            "a.xlsx",
            [
                Cell("a.xlsx", "S1", "A1", FindingKind.Phone, "0912 345 678"),
                Cell("a.xlsx", "S1", "A2", FindingKind.Phone, "0912345678"),
            ]);

        ValueGroup group = Assert.Single(Build([file]).Groups);

        Assert.Equal("0912 345 678", group.DisplayValue);
        Assert.Equal(["0912345678"], group.OtherSpellings);
    }

    [Fact]
    public void Build_MoreThanThreeOtherSpellings_ListsThreeMostFrequentFirst()
    {
        string[] spellings = ["0912345678", "0912.345.678", "0912-345-678", "+84912345678", "84912345678"];
        Finding[] findings =
        [
            .. spellings.Select((text, index) => Cell("a.xlsx", "S1", $"A{index + 1}", FindingKind.Phone, text)),
            Cell("a.xlsx", "S1", "B1", FindingKind.Phone, "+84912345678"),
            Cell("a.xlsx", "S1", "B2", FindingKind.Phone, "+84912345678"),
            Cell("a.xlsx", "S1", "B3", FindingKind.Phone, "0912.345.678"),
        ];

        ValueGroup group = Assert.Single(Build([File("a.xlsx", findings)]).Groups);

        Assert.Equal("+84912345678", group.DisplayValue);
        Assert.Equal(["0912.345.678", "0912345678", "0912-345-678"], group.OtherSpellings);
    }

    [Fact]
    public void Build_SortsByCountThenByFirstSeen()
    {
        FileScanResult file = File(
            "a.xlsx",
            [
                Cell("a.xlsx", "S1", "A1", FindingKind.Email, "one@example.com"),
                Cell("a.xlsx", "S1", "A2", FindingKind.Phone, "0911111111"),
                Cell("a.xlsx", "S1", "A3", FindingKind.Phone, "0922222222"),
                Cell("a.xlsx", "S1", "A4", FindingKind.Phone, "0922222222"),
                Cell("a.xlsx", "S1", "A5", FindingKind.Email, "two@example.com"),
            ]);

        ReviewSession session = Build([file]);

        Assert.Equal(["0922222222", "one@example.com", "0911111111", "two@example.com"], session.Groups.Select(group => group.DisplayValue));
    }

    [Fact]
    public void Build_SameValueFoundByAnotherRule_IsAnotherGroup()
    {
        FileScanResult file = File(
            "a.xlsx",
            [
                Cell("a.xlsx", "S1", "A1", FindingKind.Phone, "0912345678"),
                Cell("a.xlsx", "S1", "A2", FindingKind.Phone, "0912345678", ruleId: "custom.other"),
            ]);

        Assert.Equal(2, Build([file]).Groups.Count);
    }

    [Fact]
    public void Build_AcrossFiles_KeepsExportOrderAndLists_DistinctPlaces()
    {
        FileScanResult first = File(
            "a.xlsx",
            [
                Cell("a.xlsx", "KH_HaNoi", "A1", FindingKind.Phone, "0912345678"),
                Cell("a.xlsx", "KH_HCM", "A1", FindingKind.Phone, "0912345678"),
                Cell("a.xlsx", "KH_HaNoi", "A2", FindingKind.Phone, "0912345678"),
            ]);
        FileScanResult second = File(
            "b.docx",
            [
                Paragraph("b.docx", 3, FindingKind.Phone, "0912 345 678"),
                Cell("b.docx", "KH_HCM", "A1", FindingKind.Phone, "0912345678"),
            ]);

        ReviewSession session = Build([first, second]);

        ValueGroup group = Assert.Single(session.Groups);
        Assert.Equal([0, 0, 0, 1, 1], group.Occurrences.Select(occurrence => occurrence.FileIndex));
        Assert.Equal(["KH_HaNoi", "KH_HCM", "Thân văn bản"], group.Places);
        Assert.Equal([0, 1], group.FileIndexes);
        Assert.Equal(4, group.FilePlaceKeys.Length);
        Assert.Contains(ReviewSession.FilePlaceKey(1, session.PlaceId("Thân văn bản")), group.FilePlaceKeys);
        Assert.Contains(ReviewSession.FilePlaceKey(1, session.PlaceId("KH_HCM")), group.FilePlaceKeys);
        Assert.DoesNotContain(ReviewSession.FilePlaceKey(1, session.PlaceId("KH_HaNoi")), group.FilePlaceKeys);
    }

    [Fact]
    public void Build_MergesTheReasonsOfEveryFinding_AndTakesTheHighestConfidence()
    {
        FileScanResult file = File(
            "a.xlsx",
            [
                Cell("a.xlsx", "S1", "A1", FindingKind.Phone, "0912345678", Confidence.Medium, evidence: FindingEvidence.Format),
                Cell("a.xlsx", "S1", "A2", FindingKind.Phone, "0912345678", Confidence.Medium, evidence: FindingEvidence.ContextKeyword),
            ]);

        ValueGroup group = Assert.Single(Build([file]).Groups);

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, group.Evidence);
        Assert.Equal(Confidence.Medium, group.Confidence);
    }

    [Fact]
    public void Build_NoFiles_HasNoGroups()
    {
        ReviewSession session = Build([]);

        Assert.Empty(session.Groups);
        Assert.Equal(-1, session.PlaceId("anything"));
    }

    [Fact]
    public void Build_LargeBatch_GroupsEveryFindingOnce()
    {
        // 200,000 findings of 50,000 values over many sheets: a single pass must handle it without trouble.
        const int values = 50_000;
        const int findingCount = 200_000;
        var findings = new Finding[findingCount];
        for (int i = 0; i < findingCount; i++)
        {
            string phone = "09" + (10_000_000 + (i % values)).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            findings[i] = Cell("big.xlsx", $"Sheet{i % 300}", $"A{i + 1}", FindingKind.Phone, phone, sheetIndex: i % 300);
        }

        ReviewSession session = Build([File("big.xlsx", findings)]);

        Assert.Equal(values, session.Groups.Count);
        Assert.Equal(findingCount, session.Groups.Sum(group => group.Count));
        Assert.All(session.Groups, group => Assert.Equal(4, group.Count));
        Assert.Equal(300, session.PlaceNames.Count);
    }
}
