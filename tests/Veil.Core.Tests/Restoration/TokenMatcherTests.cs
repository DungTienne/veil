using System.Text;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Restoration;

public sealed class TokenMatcherTests
{
    private static readonly TokenMatcher _matcher = new(RestoreTestLookups.Standard());

    private static TokenMatch Single(string text, TokenMatcher? matcher = null)
    {
        IReadOnlyList<TokenMatch> matches = (matcher ?? _matcher).Find(text);
        return Assert.Single(matches);
    }

    [Fact]
    public void Find_ExactCode_IsExactAndPointsAtTheCode()
    {
        const string text = "Gọi [SĐT_001] nhé";

        TokenMatch match = Single(text);

        Assert.Equal(TokenMatchKind.Exact, match.Kind);
        Assert.Equal("[SĐT_001]", match.Pseudonym);
        Assert.Equal("[SĐT_001]", text.Substring(match.Start, match.Length));
    }

    [Theory]
    [InlineData("[SĐT_001]", "[SĐT_001]")]
    [InlineData("[SĐT_010]", "[SĐT_010]")]
    [InlineData("[EMAIL_001]", "[EMAIL_001]")]
    [InlineData("[HỘ_CHIẾU_001]", "[HỘ_CHIẾU_001]")]
    [InlineData("[KHACH_HANG_A_001]", "[KHACH_HANG_A_001]")]
    [InlineData("[NGÀY_SINH_001]", "[NGÀY_SINH_001]")]
    public void Find_EveryKindOfLabel_IsFoundExactly(string code, string pseudonym)
    {
        TokenMatch match = Single("Giá trị " + code + ".");

        Assert.Equal(TokenMatchKind.Exact, match.Kind);
        Assert.Equal(pseudonym, match.Pseudonym);
    }

    [Theory]
    [InlineData("SĐT_001", "[SĐT_001]")]
    [InlineData("[SĐT_001", "[SĐT_001]")]
    [InlineData("SĐT_001]", "[SĐT_001]")]
    [InlineData("[sđt_001]", "[SĐT_001]")]
    [InlineData("[Sđt_001]", "[SĐT_001]")]
    [InlineData("sđt_001", "[SĐT_001]")]
    [InlineData("SDT_001", "[SĐT_001]")]
    [InlineData("[SDT_001]", "[SĐT_001]")]
    [InlineData("[sdt_001]", "[SĐT_001]")]
    [InlineData("[ SĐT_001 ]", "[SĐT_001]")]
    [InlineData("[ SĐT_001]", "[SĐT_001]")]
    [InlineData("[SĐT_001 ]", "[SĐT_001]")]
    [InlineData("[SĐT _ 001]", "[SĐT_001]")]
    [InlineData("[SĐT _001]", "[SĐT_001]")]
    [InlineData("[SĐT-001]", "[SĐT_001]")]
    [InlineData("[SĐT 001]", "[SĐT_001]")]
    [InlineData("SĐT 001", "[SĐT_001]")]
    [InlineData("SDT-001", "[SĐT_001]")]
    [InlineData("[SĐT_1]", "[SĐT_001]")]
    [InlineData("[SĐT_01]", "[SĐT_001]")]
    [InlineData("[SĐT_0001]", "[SĐT_001]")]
    [InlineData("SDT_1", "[SĐT_001]")]
    [InlineData("[SĐT_10]", "[SĐT_010]")]
    [InlineData("[SĐT_0010]", "[SĐT_010]")]
    [InlineData("[sdt 2]", "[SĐT_002]")]
    [InlineData("[Email_001]", "[EMAIL_001]")]
    [InlineData("[ÉMAIL_1]", "[EMAIL_001]")]
    [InlineData("[HO CHIEU 001]", "[HỘ_CHIẾU_001]")]
    [InlineData("[Hộ-chiếu_001]", "[HỘ_CHIẾU_001]")]
    [InlineData("[HỘ CHIẾU_001]", "[HỘ_CHIẾU_001]")]
    [InlineData("ho_chieu_001", "[HỘ_CHIẾU_001]")]
    [InlineData("[HỘ_CHIẾU _001]", "[HỘ_CHIẾU_001]")]
    [InlineData("[Khach Hang A 001]", "[KHACH_HANG_A_001]")]
    [InlineData("[ngay sinh_1]", "[NGÀY_SINH_001]")]
    [InlineData("[SĐT\u00A0001]", "[SĐT_001]")]
    [InlineData("[SĐT\t001]", "[SĐT_001]")]
    public void Find_BentCode_IsFuzzyAndTakesTheWholeCode(string written, string pseudonym)
    {
        string text = "Liên hệ " + written + " để biết thêm.";

        TokenMatch match = Single(text);

        Assert.Equal(TokenMatchKind.Fuzzy, match.Kind);
        Assert.Equal(pseudonym, match.Pseudonym);
        Assert.Equal(written, text.Substring(match.Start, match.Length));
    }

    [Theory]
    [InlineData("[SĐT_001]")]
    [InlineData("SDT_001")]
    [InlineData("[sdt-1]")]
    public void Find_CodeAloneInTheText_StartsAtZero(string written)
    {
        TokenMatch match = Single(written);

        Assert.Equal(0, match.Start);
        Assert.Equal(written.Length, match.Length);
    }

    [Fact]
    public void Find_DecomposedAccents_IsFuzzyBecauseTheTextIsNotTheSame()
    {
        string written = "[HỘ_CHIẾU_001]".Normalize(NormalizationForm.FormD);

        TokenMatch match = Single("Số " + written);

        Assert.Equal(TokenMatchKind.Fuzzy, match.Kind);
        Assert.Equal("[HỘ_CHIẾU_001]", match.Pseudonym);
        Assert.Equal(written.Length, match.Length);
    }

    [Theory]
    [InlineData("XSDT_0012")]
    [InlineData("XSĐT_001")]
    [InlineData("1SDT_001")]
    [InlineData("_SDT_001")]
    [InlineData("SDT_0019")]
    [InlineData("SDT_0011")]
    [InlineData("SDT_001a")]
    [InlineData("SDT_001_2")]
    [InlineData("SDT_0012")]
    [InlineData("[SDT_003]")]
    [InlineData("[ABC_001]")]
    [InlineData("ABC_001")]
    [InlineData("[SĐT001]")]
    [InlineData("SDT001")]
    [InlineData("SĐT: 001")]
    [InlineData("SĐT     001")]
    [InlineData("SĐT")]
    [InlineData("001")]
    [InlineData("0912 345 678")]
    [InlineData("Năm 2024, số 12, mục 3.1")]
    [InlineData("XA 001")]
    [InlineData("MIP_001")]
    [InlineData("[SĐT_\n001]")]
    [InlineData("SĐT\n001")]
    [InlineData("[sđt_099]")]
    public void Find_NotACode_FindsNothing(string text)
    {
        Assert.Empty(_matcher.Find("Xem " + text + " nhé"));
        Assert.Empty(_matcher.Find(text));
    }

    [Fact]
    public void Find_NumberNotInTheLookup_IsUnknownOnlyInTheExactShape()
    {
        const string text = "Gọi [SĐT_099] hoặc [EMAIL_7] hay [HỘ_CHIẾU_1000].";

        IReadOnlyList<TokenMatch> matches = _matcher.Find(text);

        Assert.Equal(3, matches.Count);
        Assert.All(matches, match =>
        {
            Assert.Equal(TokenMatchKind.Unknown, match.Kind);
            Assert.Null(match.Pseudonym);
        });
        Assert.Equal(["[SĐT_099]", "[EMAIL_7]", "[HỘ_CHIẾU_1000]"], matches.Select(match => text.Substring(match.Start, match.Length)));
    }

    [Theory]
    [InlineData("[sđt_099]")]
    [InlineData("SĐT_099")]
    [InlineData("[ SĐT_099 ]")]
    [InlineData("[SDT_099]")]
    [InlineData("[ABC_099]")]
    public void Find_NumberNotInTheLookupAndNotTheExactShape_IsNotReported(string text)
    {
        Assert.Empty(_matcher.Find(text));
    }

    [Fact]
    public void Find_AdjacentCodes_AreSeparateMatches()
    {
        const string text = "[SĐT_001][SĐT_002][sdt_010]";

        IReadOnlyList<TokenMatch> matches = _matcher.Find(text);

        Assert.Equal(
            [("[SĐT_001]", TokenMatchKind.Exact), ("[SĐT_002]", TokenMatchKind.Exact), ("[SĐT_010]", TokenMatchKind.Fuzzy)],
            matches.Select(match => (match.Pseudonym!, match.Kind)));
        Assert.Equal([0, 9, 18], matches.Select(match => match.Start));
        Assert.Equal([9, 9, 9], matches.Select(match => match.Length));
    }

    [Fact]
    public void Find_ExactNextToFuzzy_KeepsBothWithoutOverlap()
    {
        const string text = "[SĐT_001] rồi sdt_002 và [EMAIL_001]";

        IReadOnlyList<TokenMatch> matches = _matcher.Find(text);

        Assert.Equal([TokenMatchKind.Exact, TokenMatchKind.Fuzzy, TokenMatchKind.Exact], matches.Select(match => match.Kind));
        for (int i = 1; i < matches.Count; i++)
        {
            Assert.True(matches[i - 1].Start + matches[i - 1].Length <= matches[i].Start);
        }
    }

    [Fact]
    public void Find_SameCodeTwice_ReportsBoth()
    {
        IReadOnlyList<TokenMatch> matches = _matcher.Find("[SĐT_001] và SDT_001");

        Assert.Equal(2, matches.Count);
        Assert.All(matches, match => Assert.Equal("[SĐT_001]", match.Pseudonym));
    }

    [Theory]
    [InlineData("Số: [SĐT_001], email: [EMAIL_001].", 2)]
    [InlineData("(SĐT_001); (EMAIL_001)", 2)]
    [InlineData("**[SĐT_001]**", 1)]
    [InlineData("\"SĐT_001\"", 1)]
    [InlineData("- SĐT_001\n- SĐT_002", 2)]
    [InlineData("SĐT_001/SĐT_002", 2)]
    [InlineData("liên hệ:SĐT_001,xong", 1)]
    public void Find_CodesNextToPunctuationAndVietnameseText_AreFound(string text, int count)
    {
        Assert.Equal(count, _matcher.Find(text).Count);
    }

    [Fact]
    public void Find_PunctuationAroundAFuzzyCode_IsNotPartOfTheMatch()
    {
        const string text = "Gọi (SĐT_001), nhé";

        TokenMatch match = Single(text);

        Assert.Equal("SĐT_001", text.Substring(match.Start, match.Length));
    }

    [Fact]
    public void Find_MultiLineText_GivesOffsetsInTheWholeText()
    {
        const string text = "Dòng 1 [SĐT_001]\r\nDòng 2 SDT_002\nDòng 3 trống\r\n\r\n[EMAIL_001]";

        IReadOnlyList<TokenMatch> matches = _matcher.Find(text);

        Assert.Equal(["[SĐT_001]", "SDT_002", "[EMAIL_001]"], matches.Select(match => text.Substring(match.Start, match.Length)));
    }

    [Theory]
    [InlineData("[Số liên hệ: SĐT_001]", "SĐT_001")]
    [InlineData("[SĐT_001 và email]", "SĐT_001")]
    [InlineData("[SĐT_001, SĐT_002]", "SĐT_001")]
    [InlineData("Gọi [SĐT_001 ngay", "[SĐT_001")]
    [InlineData("Gọi SĐT_001] ngay", "SĐT_001]")]
    [InlineData("[tên] gọi [SĐT_001 nhé", "[SĐT_001")]
    [InlineData("[a [SĐT_001] b]", "[SĐT_001]")]
    public void Find_LoneBracket_IsTakenOnlyWhenNothingElseClaimsIt(string text, string firstMatch)
    {
        TokenMatch match = _matcher.Find(text)[0];

        Assert.Equal(firstMatch, text.Substring(match.Start, match.Length));
    }

    [Fact]
    public void Find_LoneBracketPairAroundTwoCodes_TakesNeither()
    {
        const string text = "[SĐT_001, SĐT_002]";

        IReadOnlyList<TokenMatch> matches = _matcher.Find(text);

        Assert.Equal(["SĐT_001", "SĐT_002"], matches.Select(match => text.Substring(match.Start, match.Length)));
    }

    [Fact]
    public void Find_LongestLabelWins_WhenOneLabelEndsAnother()
    {
        // "A" and "KHACH_HANG_A" both exist.
        TokenMatch longer = Single("[KHACH HANG A 001]");
        TokenMatch shorter = Single("Nhóm A 001");

        Assert.Equal("[KHACH_HANG_A_001]", longer.Pseudonym);
        Assert.Equal("[A_001]", shorter.Pseudonym);
    }

    [Fact]
    public void Find_LabelsThatFoldTheSame_AreAmbiguousUnlessWrittenExactly()
    {
        var matcher = new TokenMatcher(RestoreTestLookups.From(("[SĐT_001]", "0912 345 678"), ("[SDT_001]", "0987 654 321")));

        Assert.Empty(matcher.Find("sdt_001"));
        Assert.Empty(matcher.Find("[sdt_001]"));
        Assert.Empty(matcher.Find("SDT_001"));
        Assert.Equal("[SĐT_001]", Single("[SĐT_001]", matcher).Pseudonym);
        Assert.Equal("[SDT_001]", Single("[SDT_001]", matcher).Pseudonym);
        Assert.Equal(TokenMatchKind.Exact, Single("[SDT_001]", matcher).Kind);
    }

    [Fact]
    public void Find_SameNumberWithDifferentPadding_IsAmbiguousUnlessWrittenExactly()
    {
        var matcher = new TokenMatcher(RestoreTestLookups.From(("[SĐT_001]", "0912 345 678"), ("[SĐT_0001]", "0987 654 321")));

        Assert.Empty(matcher.Find("[SĐT_1]"));
        Assert.Empty(matcher.Find("SĐT_001"));
        Assert.Equal("[SĐT_0001]", Single("[SĐT_0001]", matcher).Pseudonym);
        Assert.Equal("[SĐT_001]", Single("[SĐT_001]", matcher).Pseudonym);
    }

    [Fact]
    public void Find_LabelThatIsNotInTheLookup_IsNeverSearched()
    {
        var matcher = new TokenMatcher(RestoreTestLookups.From(("[EMAIL_001]", "nguyen.van.a@example.com")));

        Assert.Empty(matcher.Find("[SĐT_001] SDT_001 [IP_001]"));
        Assert.Single(matcher.Find("EMAIL_001"));
    }

    [Fact]
    public void Find_CustomLabelWithSpacesAndDigits_IsFoundWhenBent()
    {
        var matcher = new TokenMatcher(RestoreTestLookups.From(("[Khách hàng 2_001]", "Công ty X")));

        Assert.Equal(TokenMatchKind.Exact, Single("[Khách hàng 2_001]", matcher).Kind);
        Assert.Equal("[Khách hàng 2_001]", Single("khach hang 2 001", matcher).Pseudonym);
    }

    [Fact]
    public void Find_EntriesThatAreNotPseudonyms_AreIgnored()
    {
        var matcher = new TokenMatcher(RestoreTestLookups.From(("SĐT_001", "x"), ("[SĐT]", "y"), ("[_001]", "z"), ("[SĐT_x1]", "w"), ("[SĐT_002]", "ok")));

        IReadOnlyList<TokenMatch> matches = matcher.Find("SĐT_001 [SĐT] [_001] SĐT_x1 [SĐT_002]");

        Assert.Equal("[SĐT_002]", Assert.Single(matches).Pseudonym);
    }

    [Fact]
    public void Find_EmptyLookupAndEmptyText_FindNothing()
    {
        Assert.Empty(new TokenMatcher(RestoreTestLookups.From()).Find("[SĐT_001]"));
        Assert.Empty(_matcher.Find(string.Empty));
    }

    [Fact]
    public void EnumerateMatches_Span_GivesTheSameMatchesAsFind()
    {
        const string text = "A [SĐT_001] B sdt 2 C [EMAIL_9]";
        var fromEnumerator = new List<TokenMatch>();

        foreach (TokenMatch match in _matcher.EnumerateMatches(text.AsSpan()))
        {
            fromEnumerator.Add(match);
        }

        Assert.Equal(_matcher.Find(text), fromEnumerator);
        Assert.Equal(3, fromEnumerator.Count);
    }

    [Fact]
    public void Find_TextWithDigitsButNoCode_AllocatesNothing()
    {
        string text = string.Concat(Enumerable.Repeat("Năm 2024, số nhà 12 đường Lê Lợi, kế toán 3 người, thoại 5, tầng 7. ", 50));

        // Warm up: the first calls fill the fold table and compile the code.
        for (int i = 0; i < 20; i++)
        {
            Count(text);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = Count(text);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, count);
        Assert.Equal(0, allocated);

        static int Count(string value)
        {
            int total = 0;
            foreach (TokenMatch unused in _matcher.EnumerateMatches(value.AsSpan()))
            {
                total++;
            }

            return total;
        }
    }

    [Fact]
    public void ToString_Match_ContainsNoOriginalValue()
    {
        string text = _matcher.Find("[SĐT_001]")[0].ToString();

        Assert.DoesNotContain("0912", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_Lookup_RevealsNoValue()
    {
        string text = RestoreTestLookups.Standard().ToString();

        Assert.DoesNotContain("0912", text, StringComparison.Ordinal);
        Assert.DoesNotContain("nguyen", text, StringComparison.Ordinal);
        Assert.Contains("Codes = 9", text, StringComparison.Ordinal);
    }
}
