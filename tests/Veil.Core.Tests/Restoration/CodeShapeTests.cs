using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Restoration;

public sealed class CodeShapeTests
{
    private static string[] CodesOf(string text)
    {
        var shape = new CodeShape();
        shape.Add(text);
        return [.. shape.Codes.Order(StringComparer.Ordinal)];
    }

    [Theory]
    [InlineData("Gọi [SĐT_001] ngay", "[SĐT_001]")]
    [InlineData("[EMAIL_001]", "[EMAIL_001]")]
    [InlineData("[NGÀY_SINH_012]", "[NGÀY_SINH_012]")]
    [InlineData("[A_1]", "[A_1]")]
    [InlineData("[Mã khách hàng_007]", "[Mã khách hàng_007]")]
    [InlineData("xin [x] rồi [SĐT_002].", "[SĐT_002]")]
    [InlineData("[[SĐT_003]]", "[SĐT_003]")]
    public void Add_CodeOfTheExactShape_IsCollected(string text, string expected)
    {
        Assert.Equal([expected], CodesOf(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Không có mã")]
    [InlineData("[SĐT]")]
    [InlineData("[SĐT_]")]
    [InlineData("[_001]")]
    [InlineData("[SĐT_00a]")]
    [InlineData("[SĐT 001]")]
    [InlineData("SĐT_001")]
    [InlineData("[SĐT_001")]
    [InlineData("[SĐT_\n001]")]
    [InlineData("[ghi chú: xem phần 2_b]")]
    public void Add_TextThatIsNotACode_IsIgnored(string text)
    {
        Assert.Empty(CodesOf(text));
    }

    [Fact]
    public void Add_RepeatedAndManyCodes_AreCollectedOnceEach()
    {
        Assert.Equal(["[EMAIL_001]", "[SĐT_001]"], CodesOf("[SĐT_001] [SĐT_001] [EMAIL_001] [SĐT_001]"));
    }

    [Fact]
    public void Add_LabelWithAnUnderscoreInside_KeepsTheLastUnderscoreAsTheNumberSeparator()
    {
        Assert.Equal(["[CĂN_CƯỚC_004]"], CodesOf("số [CĂN_CƯỚC_004]"));
    }

    [Fact]
    public void Add_CodeTooLong_IsIgnored()
    {
        Assert.Empty(CodesOf("[" + new string('a', 100) + "_001]"));
    }
}
