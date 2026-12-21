using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Redaction;
using Veil.Core.Restoration;
using Veil.Core.Tests.Pipeline;
using Veil.Core.Tests.Redaction;
using Xunit;

namespace Veil.Core.Tests.Restoration;

public sealed class TextRestorerTests
{
    private static readonly PseudonymLookup _lookup = RestoreTestLookups.Standard();

    private static TextRestorer CreateRestorer() => new(_lookup);

    [Fact]
    public void Restore_ExactCodes_PutTheOriginalsBack()
    {
        TextRestoreResult result = CreateRestorer().Restore("Gọi [SĐT_001] hoặc mail [EMAIL_001].");

        Assert.Equal("Gọi 0912 345 678 hoặc mail nguyen.van.a@example.com.", result.Text);
        Assert.Equal(2, result.ExactCount);
        Assert.Equal(0, result.AcceptedFuzzyCount);
        Assert.Empty(result.Pending);
        Assert.Empty(result.Unknown);
    }

    [Fact]
    public void Restore_RestoredSpans_PointAtTheValuesInTheOutput()
    {
        TextRestoreResult result = CreateRestorer().Restore("A [SĐT_001], B [EMAIL_001], C [SĐT_001]!");

        Assert.Equal(
            ["0912 345 678", "nguyen.van.a@example.com", "0912 345 678"],
            result.Restored.Select(span => result.Text.Substring(span.Start, span.Length)));
        Assert.Equal(["[SĐT_001]", "[EMAIL_001]", "[SĐT_001]"], result.Restored.Select(span => span.Pseudonym));
        Assert.All(result.Restored, span => Assert.Equal(TokenMatchKind.Exact, span.Kind));
    }

    [Fact]
    public void Restore_NothingToRestore_ReturnsTheSameTextAndEmptyLists()
    {
        const string text = "Không có mã nào ở đây, chỉ có số 12 và năm 2024.";

        TextRestoreResult result = CreateRestorer().Restore(text);

        Assert.Same(text, result.Text);
        Assert.Empty(result.Restored);
        Assert.Empty(result.Pending);
        Assert.Empty(result.Unknown);
        Assert.Empty(result.FoundPseudonyms);
        Assert.Equal(0, result.ExactCount);
    }

    [Fact]
    public void Restore_EmptyText_ReturnsEmptyText()
    {
        Assert.Equal(string.Empty, CreateRestorer().Restore(string.Empty).Text);
    }

    [Fact]
    public void Restore_BentCode_WaitsForTheUserByDefault()
    {
        const string text = "Số của tôi là SDT_001, cảm ơn.";

        TextRestoreResult result = CreateRestorer().Restore(text);

        Assert.Equal(text, result.Text);
        PendingFuzzyMatch pending = Assert.Single(result.Pending);
        Assert.Equal(text.IndexOf("SDT_001", StringComparison.Ordinal), pending.InputStart);
        Assert.Equal("SDT_001".Length, pending.InputLength);
        Assert.Equal("SDT_001", pending.MatchedText);
        Assert.Equal("[SĐT_001]", pending.Pseudonym);
        Assert.Equal("Số của tôi là", pending.Context.Before);
        Assert.Equal(", cảm ơn.", pending.Context.After);
        Assert.Empty(result.Restored);
    }

    [Fact]
    public void Restore_PendingMatch_LetsTheScreenFindTheProposedValue()
    {
        TextRestoreResult result = CreateRestorer().Restore("SDT_001");

        Assert.True(_lookup.TryGetEntry(Assert.Single(result.Pending).Pseudonym, out RecoveryEntry? entry));
        Assert.Equal(RestoreTestLookups.FirstPhone, entry.Original);
    }

    [Fact]
    public void Restore_AcceptAll_RestoresExactAndBentCodes()
    {
        TextRestoreResult result = CreateRestorer().Restore("[SĐT_001] / sdt_002 / [ EMAIL_1 ]", FuzzyAcceptance.All);

        Assert.Equal("0912 345 678 / 0987 654 321 / nguyen.van.a@example.com", result.Text);
        Assert.Equal(1, result.ExactCount);
        Assert.Equal(2, result.AcceptedFuzzyCount);
        Assert.Empty(result.Pending);
        Assert.Equal([TokenMatchKind.Exact, TokenMatchKind.Fuzzy, TokenMatchKind.Fuzzy], result.Restored.Select(span => span.Kind));
    }

    [Fact]
    public void Restore_AcceptSome_RestoresOnlyThoseAndKeepsTheRestPending()
    {
        const string text = "sdt_001 | sdt_002 | sdt_010";
        TextRestorer restorer = CreateRestorer();
        TextRestoreResult first = restorer.Restore(text);
        int[] starts = [.. first.Pending.Select(item => item.InputStart)];

        TextRestoreResult second = restorer.Restore(text, FuzzyAcceptance.Only([starts[0], starts[2]]));

        Assert.Equal("0912 345 678 | sdt_002 | 0900 000 010", second.Text);
        Assert.Equal(2, second.AcceptedFuzzyCount);
        PendingFuzzyMatch left = Assert.Single(second.Pending);
        Assert.Equal(starts[1], left.InputStart);
        Assert.Equal("[SĐT_002]", left.Pseudonym);
    }

    [Fact]
    public void Restore_AcceptNothing_EqualsTheDefault()
    {
        const string text = "sdt_001 và [SĐT_002]";
        TextRestorer restorer = CreateRestorer();

        TextRestoreResult none = restorer.Restore(text, FuzzyAcceptance.Only([]));
        TextRestoreResult byDefault = restorer.Restore(text);

        Assert.Equal(byDefault.Text, none.Text);
        Assert.Equal(byDefault.Pending, none.Pending);
    }

    [Fact]
    public void Restore_AcceptedStartOfAnExactCodeOrNothing_ChangesNothing()
    {
        const string text = "[SĐT_001] và sdt_002";
        TextRestoreResult result = CreateRestorer().Restore(text, FuzzyAcceptance.Only([999, -1]));

        Assert.Equal("0912 345 678 và sdt_002", result.Text);
        Assert.Single(result.Pending);
    }

    [Fact]
    public void Restore_SameInputTwice_IsDeterministic()
    {
        const string text = "[SĐT_001]\r\nsdt_002 và [SĐT_077]\n[EMAIL_001]";
        TextRestorer restorer = CreateRestorer();
        FuzzyAcceptance accepted = FuzzyAcceptance.All;

        TextRestoreResult first = restorer.Restore(text, accepted);
        TextRestoreResult second = restorer.Restore(text, accepted);

        Assert.Equal(first.Text, second.Text);
        Assert.Equal(first.Restored, second.Restored);
        Assert.Equal(first.Unknown, second.Unknown);
    }

    [Fact]
    public void Restore_UnknownCode_IsReportedAndLeftAsWritten()
    {
        const string text = "Gọi [SĐT_099] hoặc [SĐT_001].";

        TextRestoreResult result = CreateRestorer().Restore(text);

        Assert.Equal("Gọi [SĐT_099] hoặc 0912 345 678.", result.Text);
        UnknownCode unknown = Assert.Single(result.Unknown);
        Assert.Equal("[SĐT_099]", unknown.Text);
        Assert.Equal(text.IndexOf("[SĐT_099]", StringComparison.Ordinal), unknown.InputStart);
        Assert.Equal(1, result.ExactCount);
    }

    [Fact]
    public void Restore_CodesInTheLookupThatAreFound_AreListedSoTheLostOnesCanBeFound()
    {
        TextRestoreResult result = CreateRestorer().Restore("[SĐT_001] rồi sdt_002 và [SĐT_099]");

        Assert.Equal(["[SĐT_001]", "[SĐT_002]"], result.FoundPseudonyms.Order(StringComparer.Ordinal));
        string[] lost = [.. _lookup.Pseudonyms.Except(result.FoundPseudonyms)];
        Assert.Equal(_lookup.Count - 2, lost.Length);
        Assert.Contains("[EMAIL_001]", lost);
    }

    [Fact]
    public void Restore_LineBreaksAndBlankLines_StayExactlyAsTheyWere()
    {
        const string text = "Dòng 1: [SĐT_001]\r\n\r\nDòng 2:\tsdt_002\n\n[EMAIL_001]\r\n";

        TextRestoreResult result = CreateRestorer().Restore(text, FuzzyAcceptance.All);

        Assert.Equal("Dòng 1: 0912 345 678\r\n\r\nDòng 2:\t0987 654 321\n\nnguyen.van.a@example.com\r\n", result.Text);
    }

    [Fact]
    public void Restore_AdjacentCodes_AreRestoredSideBySide()
    {
        TextRestoreResult result = CreateRestorer().Restore("[SĐT_001][SĐT_002]");

        Assert.Equal("0912 345 6780987 654 321", result.Text);
        Assert.Equal([0, 12], result.Restored.Select(span => span.Start));
    }

    [Fact]
    public void Restore_OriginalThatLooksLikeACode_IsNotRestoredAgain()
    {
        PseudonymLookup lookup = RestoreTestLookups.From(("[SĐT_001]", "[SĐT_002]"), ("[SĐT_002]", "x"));

        TextRestoreResult result = new TextRestorer(lookup).Restore("[SĐT_001]");

        Assert.Equal("[SĐT_002]", result.Text);
    }

    [Fact]
    public void Restore_ValueWithTwoSpellings_UsesTheFirstSpelling()
    {
        var cleaner = new TextCleaner(PipelineTestData.MockupProfile(), new Random(1));
        string cleaned = cleaner.Run("Gọi 0912 345 678, sau đó +84912345678.").CleanedText;

        TextRestoreResult result = new TextRestorer(cleaner.CreatePseudonymLookup()).Restore(cleaned);

        Assert.Equal("Gọi 0912 345 678, sau đó 0912 345 678.", result.Text);
    }

    [Fact]
    public void Restore_TextCleanerOutput_RoundTripsTheMockupText()
    {
        var cleaner = new TextCleaner(PipelineTestData.MockupProfile(), new Random(1));
        string cleaned = cleaner.Run(PipelineTestData.MockupText).CleanedText;

        TextRestoreResult result = new TextRestorer(cleaner.CreatePseudonymLookup()).Restore(cleaned);

        // The ID number is masked, not pseudonymized, so it stays masked; "+84 987 654 321" is written the way it was first seen.
        Assert.Equal(PipelineTestData.MockupText.Replace("001095012345", "************", StringComparison.Ordinal), result.Text);
        Assert.Empty(result.Pending);
        Assert.Empty(result.Unknown);
        Assert.Equal(4, result.ExactCount);
    }

    [Fact]
    public void Restore_BentTextCleanerOutput_RoundTripsAfterTheUserAccepts()
    {
        var cleaner = new TextCleaner(PipelineTestData.MockupProfile(), new Random(1));
        string cleaned = cleaner.Run(PipelineTestData.MockupText).CleanedText;
        string bent = cleaned
            .Replace("[SĐT_001]", "sdt_001", StringComparison.Ordinal)
            .Replace("[EMAIL_001]", "[ Email 1 ]", StringComparison.Ordinal)
            .Replace("[SĐT_002]", "SDT 2", StringComparison.Ordinal);
        TextRestorer restorer = new(cleaner.CreatePseudonymLookup());

        TextRestoreResult review = restorer.Restore(bent);
        TextRestoreResult accepted = restorer.Restore(bent, FuzzyAcceptance.Only(review.Pending.Select(item => item.InputStart)));

        Assert.Equal(3, review.Pending.Count);
        Assert.Equal(PipelineTestData.MockupText.Replace("001095012345", "************", StringComparison.Ordinal), accepted.Text);
        Assert.Empty(accepted.Pending);
    }

    [Fact]
    public void CreatePseudonymLookup_LaterCleaning_DoesNotChangeAnEarlierLookup()
    {
        var cleaner = new TextCleaner(PipelineTestData.MockupProfile(), new Random(1));
        cleaner.Run("Gọi 0912 345 678");
        PseudonymLookup before = cleaner.CreatePseudonymLookup();

        cleaner.Run("Gọi 0987 654 321");
        PseudonymLookup after = cleaner.CreatePseudonymLookup();

        Assert.Equal(1, before.Count);
        Assert.Equal(2, after.Count);
    }

    [Fact]
    public void CreatePseudonymLookup_AfterReset_IsEmpty()
    {
        var cleaner = new TextCleaner(PipelineTestData.MockupProfile(), new Random(1));
        cleaner.Run("Gọi 0912 345 678");

        cleaner.Reset();

        Assert.Equal(0, cleaner.CreatePseudonymLookup().Count);
    }

    [Fact]
    public void PseudonymLookup_FromMap_HoldsTheFirstSpellingOfEachPseudonym()
    {
        var map = new PseudonymMap();
        string pseudonym = map.GetPseudonym("SĐT", RedactionTestData.Finding(FindingKind.Phone, "0912 345 678"));
        map.GetPseudonym("SĐT", RedactionTestData.Finding(FindingKind.Phone, "+84912345678"));

        PseudonymLookup lookup = PseudonymLookup.From(map);

        Assert.Equal(1, lookup.Count);
        Assert.True(lookup.TryGetEntry(pseudonym, out RecoveryEntry? entry));
        Assert.Equal("0912 345 678", entry.Original);
        Assert.False(lookup.TryGetEntry("[SĐT_002]", out _));
    }

    [Fact]
    public void PseudonymLookup_FromKey_HoldsTheEntriesOfTheKey()
    {
        RecoveryKey key = RecoveryTestData.Key();

        PseudonymLookup lookup = PseudonymLookup.From(key);

        Assert.Equal(key.Entries.Count, lookup.Count);
        Assert.Equal(key.Entries.Keys.Order(StringComparer.Ordinal), lookup.Pseudonyms.Order(StringComparer.Ordinal));
        Assert.True(lookup.TryGetEntry("[EMAIL_001]", out RecoveryEntry? entry));
        Assert.Equal("nguyen.van.a@example.com", entry.Original);
    }

    [Fact]
    public void ToString_ResultAndItems_RevealNoOriginalValueOrSurroundingText()
    {
        TextRestoreResult result = CreateRestorer().Restore("Chị Hà gọi [SĐT_001] và sdt_002 nhé, [SĐT_099]");

        string text = result.ToString();
        string pending = Assert.Single(result.Pending).ToString();

        Assert.DoesNotContain("0912", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Chị Hà", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0912", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("0987", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("gọi", pending, StringComparison.Ordinal);
        Assert.Contains("Pending = 1", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Restore_SharedMatcher_GivesTheSameResultAsOwnMatcher()
    {
        var matcher = new TokenMatcher(_lookup);
        const string text = "[SĐT_001] sdt_002";

        Assert.Equal(new TextRestorer(matcher).Restore(text, FuzzyAcceptance.All).Text, CreateRestorer().Restore(text, FuzzyAcceptance.All).Text);
    }
}
