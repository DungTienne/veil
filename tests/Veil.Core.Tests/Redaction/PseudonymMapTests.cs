using Veil.Core.Model;
using Veil.Core.Redaction;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Redaction;

public sealed class PseudonymMapTests
{
    private static Finding Phone(string value) => RedactionTestData.Finding(FindingKind.Phone, value);

    private static Finding Email(string value) => RedactionTestData.Finding(FindingKind.Email, value);

    [Fact]
    public void GetPseudonym_NewValues_NumbersFromOne()
    {
        var map = new PseudonymMap();

        Assert.Equal("[SĐT_001]", map.GetPseudonym("SĐT", Phone("0912345678")));
        Assert.Equal("[SĐT_002]", map.GetPseudonym("SĐT", Phone("0387654321")));
    }

    [Fact]
    public void GetPseudonym_SameNumberWrittenDifferently_ReturnsSamePseudonym()
    {
        var map = new PseudonymMap();

        string first = map.GetPseudonym("SĐT", Phone("0912 345 678"));
        string second = map.GetPseudonym("SĐT", Phone("+84912345678"));
        string third = map.GetPseudonym("SĐT", Phone("912345678"));

        Assert.Equal("[SĐT_001]", first);
        Assert.Equal(first, second);
        Assert.Equal(first, third);
    }

    [Fact]
    public void GetPseudonym_EmailWithDifferentCase_ReturnsSamePseudonym()
    {
        var map = new PseudonymMap();

        string first = map.GetPseudonym("EMAIL", Email("Nguyen@Gmail.com"));
        string second = map.GetPseudonym("EMAIL", Email("nguyen@gmail.COM"));

        Assert.Equal("[EMAIL_001]", first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void GetPseudonym_CustomValueWithDifferentCase_ReturnsSamePseudonym()
    {
        var map = new PseudonymMap();
        var upper = RedactionTestData.Finding(FindingKind.Custom, "KHÁCH HÀNG A");
        var lower = RedactionTestData.Finding(FindingKind.Custom, "khách hàng a");

        Assert.Equal(map.GetPseudonym("KHACH_HANG", upper), map.GetPseudonym("KHACH_HANG", lower));
    }

    [Fact]
    public void GetPseudonym_DifferentLabels_CountSeparately()
    {
        var map = new PseudonymMap();

        Assert.Equal("[SĐT_001]", map.GetPseudonym("SĐT", Phone("0912345678")));
        Assert.Equal("[EMAIL_001]", map.GetPseudonym("EMAIL", Email("a@x.com")));
        Assert.Equal("[SĐT_002]", map.GetPseudonym("SĐT", Phone("0387654321")));
        Assert.Equal("[EMAIL_002]", map.GetPseudonym("EMAIL", Email("b@x.com")));
    }

    [Fact]
    public void GetPseudonym_SameValueUnderTwoLabels_GetsOnePseudonymPerLabel()
    {
        var map = new PseudonymMap();
        var finding = Phone("0912345678");

        Assert.Equal("[A_001]", map.GetPseudonym("A", finding));
        Assert.Equal("[B_001]", map.GetPseudonym("B", finding));
        Assert.Equal("[A_001]", map.GetPseudonym("A", finding));
    }

    [Fact]
    public void GetPseudonym_MoreThan999Values_GrowsBeyondThreeDigits()
    {
        var map = new PseudonymMap();
        string last = string.Empty;
        for (int i = 1; i <= 1000; i++)
        {
            last = map.GetPseudonym("X", RedactionTestData.Finding(FindingKind.Custom, $"value-{i}"));
            if (i == 999)
            {
                Assert.Equal("[X_999]", last);
            }
        }

        Assert.Equal("[X_1000]", last);
    }

    [Fact]
    public void GetPseudonym_SameCallOrder_GivesSameResults()
    {
        string[] values = ["0912345678", "0387654321", "+84912345678", "0905111222"];

        string[] Run()
        {
            var map = new PseudonymMap();
            return [.. values.Select(value => map.GetPseudonym("SĐT", Phone(value)))];
        }

        Assert.Equal(Run(), Run());
        Assert.Equal(["[SĐT_001]", "[SĐT_002]", "[SĐT_001]", "[SĐT_003]"], Run());
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void GetPseudonym_MissingLabel_Throws(string? label)
    {
        var map = new PseudonymMap();

        Assert.ThrowsAny<ArgumentException>(() => map.GetPseudonym(label!, Phone("0912345678")));
    }

    [Fact]
    public void GetPseudonym_NullFinding_Throws()
    {
        var map = new PseudonymMap();

        Assert.Throws<ArgumentNullException>(() => map.GetPseudonym("SĐT", null!));
    }

    [Fact]
    public void GetFake_SameValue_ReturnsSameFake()
    {
        var map = new PseudonymMap(new Random(1));

        string first = map.GetFake(Phone("0912 345 678"));
        string second = map.GetFake(Phone("0912 345 678"));
        string otherSpelling = map.GetFake(Phone("+84912345678"));

        Assert.Equal(first, second);
        Assert.Equal(first, otherSpelling);
        Assert.NotEqual("0912 345 678", first);
    }

    [Fact]
    public void GetFake_SameSeed_IsReproducible()
    {
        string[] values = ["0912345678", "0387654321", "0905 111 222"];

        string[] Run(int seed)
        {
            var map = new PseudonymMap(new Random(seed));
            return [.. values.Select(value => map.GetFake(Phone(value)))];
        }

        Assert.Equal(Run(42), Run(42));
        Assert.NotEqual(Run(42), Run(43));
    }

    [Fact]
    public void GetFake_DefaultRandom_DoesNotThrowAndDiffersFromOriginal()
    {
        var map = new PseudonymMap();

        Assert.NotEqual("0912345678", map.GetFake(Phone("0912345678")));
    }

    [Fact]
    public void GetFake_ManyValues_AllDifferentFromEachOtherAndFromTheOriginals()
    {
        var map = new PseudonymMap(new Random(7));
        var originals = new HashSet<string>();
        var fakes = new HashSet<string>();
        for (int i = 0; i < 300; i++)
        {
            string original = $"09{i:D8}";
            originals.Add(original);
            fakes.Add(map.GetFake(Phone(original)));
        }

        Assert.Equal(300, fakes.Count);
        Assert.Empty(fakes.Intersect(originals));
    }

    [Fact]
    public void GetFake_ValueWithoutLettersOrDigits_ReturnsItAndDoesNotMarkItGenerated()
    {
        var map = new PseudonymMap();
        var finding = RedactionTestData.Finding(FindingKind.Custom, "---");

        Assert.Equal("---", map.GetFake(finding));
        Assert.False(map.IsGenerated("---"));
    }

    [Fact]
    public void GetFake_EmptyValue_ReturnsEmpty()
    {
        var map = new PseudonymMap();

        Assert.Equal(string.Empty, map.GetFake(RedactionTestData.Finding(FindingKind.Custom, string.Empty)));
        Assert.False(map.IsGenerated(string.Empty));
    }

    [Fact]
    public void GetFake_NullFinding_Throws()
    {
        var map = new PseudonymMap();

        Assert.Throws<ArgumentNullException>(() => map.GetFake(null!));
    }

    [Fact]
    public void IsGenerated_PseudonymAndFake_ReturnsTrue()
    {
        var map = new PseudonymMap(new Random(3));
        string pseudonym = map.GetPseudonym("SĐT", Phone("0912345678"));
        string fake = map.GetFake(Email("nguyen@gmail.com"));

        Assert.True(map.IsGenerated(pseudonym));
        Assert.True(map.IsGenerated(fake));
    }

    [Fact]
    public void IsGenerated_OriginalOrUnknownText_ReturnsFalse()
    {
        var map = new PseudonymMap(new Random(3));
        map.GetPseudonym("SĐT", Phone("0912345678"));
        map.GetFake(Phone("0387654321"));

        Assert.False(map.IsGenerated("0912345678"));
        Assert.False(map.IsGenerated("0387654321"));
        Assert.False(map.IsGenerated("[SĐT_002]"));
        Assert.False(map.IsGenerated(string.Empty));
    }

    [Fact]
    public void IsGenerated_NullText_Throws()
    {
        var map = new PseudonymMap();

        Assert.Throws<ArgumentNullException>(() => map.IsGenerated(null!));
    }

    [Fact]
    public void ToString_AfterStoringValues_DoesNotRevealThem()
    {
        var map = new PseudonymMap();
        map.GetPseudonym("SĐT", Phone("0912345678"));
        map.GetFake(Phone("0387654321"));

        string text = map.ToString()!;

        Assert.DoesNotContain("0912345678", text);
        Assert.DoesNotContain("0387654321", text);
    }

    [Fact]
    public void TryGetRecoveryEntry_ValueSeenTwiceWithDifferentSpelling_KeepsTheFirstSpelling()
    {
        var map = new PseudonymMap();

        string pseudonym = map.GetPseudonym("SĐT", Phone("0912 345 678"));
        map.GetPseudonym("SĐT", Phone("+84912345678"));
        map.GetPseudonym("SĐT", Phone("912345678"));

        Assert.True(map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? entry));
        Assert.Equal("0912 345 678", entry.Original);
        Assert.Null(entry.Cell);
    }

    [Fact]
    public void TryGetRecoveryEntry_EveryPseudonym_HasItsOwnEntry()
    {
        var map = new PseudonymMap();

        string phone = map.GetPseudonym("SĐT", Phone("0912345678"));
        string email = map.GetPseudonym("EMAIL", Email("a@example.com"));

        Assert.True(map.TryGetRecoveryEntry(phone, out RecoveryEntry? phoneEntry));
        Assert.True(map.TryGetRecoveryEntry(email, out RecoveryEntry? emailEntry));
        Assert.Equal("0912345678", phoneEntry.Original);
        Assert.Equal("a@example.com", emailEntry.Original);
    }

    [Fact]
    public void TryGetRecoveryEntry_FindingFromAWholeNumericCell_RemembersTheCell()
    {
        var map = new PseudonymMap();
        var cell = new OriginalCell(OriginalCellKind.Number, "912345678");

        string pseudonym = map.GetPseudonym("SĐT", Phone("912345678") with { Cell = cell });

        Assert.True(map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? entry));
        Assert.Equal(cell, entry.Cell);
    }

    [Fact]
    public void TryGetRecoveryEntry_FirstSpellingWasText_KeepsItAndTakesTheCellOfALaterFinding()
    {
        var map = new PseudonymMap();
        var cell = new OriginalCell(OriginalCellKind.Number, "912345678");

        string pseudonym = map.GetPseudonym("SĐT", Phone("0912345678"));
        map.GetPseudonym("SĐT", Phone("912345678") with { Cell = cell });

        Assert.True(map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? entry));
        Assert.Equal("0912345678", entry.Original);
        Assert.Equal(cell, entry.Cell);
    }

    [Fact]
    public void TryGetRecoveryEntry_FirstSpellingWasANumericCell_UsesTheFirstTextSpellingAndKeepsTheCell()
    {
        var map = new PseudonymMap();
        var cell = new OriginalCell(OriginalCellKind.Number, "912345678");

        string pseudonym = map.GetPseudonym("SĐT", Phone("912345678") with { Cell = cell });
        Assert.True(map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? beforeText));
        Assert.Equal("912345678", beforeText.Original);

        map.GetPseudonym("SĐT", Phone("0912 345 678"));
        map.GetPseudonym("SĐT", Phone("+84912345678"));

        Assert.True(map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? entry));
        Assert.Equal("0912 345 678", entry.Original);
        Assert.Equal(cell, entry.Cell);
    }

    [Fact]
    public void TryGetRecoveryEntry_OnlyCellFindings_UsesTheFirstCellForSpellingAndCell()
    {
        var map = new PseudonymMap();
        var first = new OriginalCell(OriginalCellKind.Number, "912345678");
        var second = new OriginalCell(OriginalCellKind.Number, "0912345678");

        string pseudonym = map.GetPseudonym("SĐT", Phone("912345678") with { Cell = first });
        map.GetPseudonym("SĐT", Phone("0912345678") with { Cell = second });

        Assert.True(map.TryGetRecoveryEntry(pseudonym, out RecoveryEntry? entry));
        Assert.Equal("912345678", entry.Original);
        Assert.Equal(first, entry.Cell);
    }

    [Fact]
    public void GetPseudonym_SpellingPreferenceForText_DoesNotChangeTheNumbering()
    {
        var map = new PseudonymMap();
        var cell = new OriginalCell(OriginalCellKind.Number, "912345678");

        string phone = map.GetPseudonym("SĐT", Phone("912345678") with { Cell = cell });
        string other = map.GetPseudonym("SĐT", Phone("0387654321"));
        string again = map.GetPseudonym("SĐT", Phone("0912345678"));

        Assert.Equal("[SĐT_001]", phone);
        Assert.Equal("[SĐT_002]", other);
        Assert.Equal(phone, again);
    }

    [Fact]
    public void SnapshotRecoveryEntries_AfterLaterSpellings_HoldsTheSettledEntries()
    {
        var map = new PseudonymMap();
        var cell = new OriginalCell(OriginalCellKind.Number, "912345678");
        string pseudonym = map.GetPseudonym("SĐT", Phone("912345678") with { Cell = cell });
        map.GetPseudonym("SĐT", Phone("0912345678"));

        RecoveryEntry entry = map.SnapshotRecoveryEntries()[pseudonym];

        Assert.Equal("0912345678", entry.Original);
        Assert.Equal(cell, entry.Cell);
    }

    [Fact]
    public void TryGetRecoveryEntry_UnknownPseudonymOrFakeValue_ReturnsFalse()
    {
        var map = new PseudonymMap(new Random(1));
        map.GetPseudonym("SĐT", Phone("0912345678"));
        string fake = map.GetFake(Phone("0387654321"));

        Assert.False(map.TryGetRecoveryEntry("[SĐT_002]", out _));
        Assert.False(map.TryGetRecoveryEntry(fake, out _));
        Assert.Throws<ArgumentNullException>(() => map.TryGetRecoveryEntry(null!, out _));
    }
}
