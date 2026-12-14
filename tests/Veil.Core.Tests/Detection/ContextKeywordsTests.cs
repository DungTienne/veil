using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class ContextKeywordsTests
{
    [Theory]
    [InlineData("SĐT: 0912345678", true)]
    [InlineData("sdt0912345678", true)]
    [InlineData("Số điện thoại 0912345678", true)]
    [InlineData("hotel 0912345678", false)]
    [InlineData("Telephone 0912345678", false)]
    [InlineData("Mã đơn 0912345678", false)]
    [InlineData("0912345678", false)]
    public void IsNear_KeywordBeforeMatch_FollowsWholeWordRule(string text, bool expected)
    {
        var segment = DetectionTestData.Segment(text);
        var matchStart = text.IndexOf("0912345678", StringComparison.Ordinal);

        Assert.Equal(expected, ContextKeywords.Phone.IsNear(segment, matchStart));
    }

    [Fact]
    public void IsNear_KeywordAfterMatch_IsIgnored()
    {
        var segment = DetectionTestData.Segment("0912345678 SĐT");

        Assert.False(ContextKeywords.Phone.IsNear(segment, 0));
    }

    [Fact]
    public void IsNear_KeywordBeyondWindow_IsIgnored()
    {
        var text = "sdt " + new string('x', 30) + "0912345678";

        Assert.False(ContextKeywords.Phone.IsNear(DetectionTestData.Segment(text), text.Length - 10));
    }

    [Fact]
    public void IsNear_KeywordJustInsideWindow_IsFound()
    {
        var text = "sdt" + new string(' ', 27) + "0912345678";

        Assert.True(ContextKeywords.Phone.IsNear(DetectionTestData.Segment(text), text.Length - 10));
    }

    [Fact]
    public void IsNear_KeywordInContext_IsFound()
    {
        Assert.True(ContextKeywords.Phone.IsNear(DetectionTestData.Segment("0912345678", "Số điện thoại"), 0));
    }

    [Fact]
    public void IsNear_KeywordOfOtherSet_IsIgnored()
    {
        var segment = DetectionTestData.Segment("123456789", "CMND");

        Assert.False(ContextKeywords.Phone.IsNear(segment, 0));
        Assert.True(ContextKeywords.LegacyId.IsNear(segment, 0));
        Assert.False(ContextKeywords.CitizenId.IsNear(segment, 0));
    }

    [Theory]
    [InlineData("Số CCCD")]
    [InlineData("căn cước công dân")]
    [InlineData("CAN CUOC")]
    [InlineData("Số định danh cá nhân")]
    public void IsNear_CitizenIdKeywords_AreFound(string context)
    {
        Assert.True(ContextKeywords.CitizenId.IsNear(DetectionTestData.Segment("079095123456", context), 0));
    }

    [Theory]
    [InlineData("SĐT: 0912345678", null, FindingEvidence.ContextKeyword)]
    [InlineData("0912345678", "Số điện thoại", FindingEvidence.ColumnHeader)]
    [InlineData("SĐT 0912345678", "Số điện thoại", FindingEvidence.ContextKeyword)]
    [InlineData("0912345678", "Mã đơn", FindingEvidence.None)]
    [InlineData("0912345678", null, FindingEvidence.None)]
    public void Match_KeywordInTextOrContext_TellsWhereItWasFound(string text, string? context, FindingEvidence expected)
    {
        var segment = DetectionTestData.Segment(text, context);
        var matchStart = text.IndexOf("0912345678", StringComparison.Ordinal);

        Assert.Equal(expected, ContextKeywords.Phone.Match(segment, matchStart));
        Assert.Equal(expected != FindingEvidence.None, ContextKeywords.Phone.IsNear(segment, matchStart));
    }

    [Fact]
    public void IsNear_MatchStartOutOfRange_DoesNotThrow()
    {
        var segment = DetectionTestData.Segment("abc");

        Assert.False(ContextKeywords.Phone.IsNear(segment, 100));
        Assert.False(ContextKeywords.Phone.IsNear(segment, -5));
    }
}
