using Veil.Core.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class DateStylesTests
{
    [Theory]
    [InlineData(14u, true)]
    [InlineData(22u, true)]
    [InlineData(27u, true)]
    [InlineData(47u, true)]
    [InlineData(58u, true)]
    [InlineData(81u, true)]
    [InlineData(0u, false)]
    [InlineData(1u, false)]
    [InlineData(23u, false)]
    [InlineData(37u, false)]
    [InlineData(49u, false)]
    [InlineData(164u, false)]
    public void IsBuiltInDateFormat_Id_ReturnsExpected(uint id, bool expected)
    {
        Assert.Equal(expected, DateStyles.IsBuiltInDateFormat(id));
    }

    [Theory]
    [InlineData("dd/mm/yyyy", true)]
    [InlineData("yyyy-mm-dd hh:mm:ss", true)]
    [InlineData("h:mm AM/PM", true)]
    [InlineData("[$-409]d\\-mmm\\-yy", true)]
    [InlineData("[h]:mm:ss", true)]
    [InlineData("[mm]:ss", true)]
    [InlineData("mmmm d, yyyy", true)]
    [InlineData("General", false)]
    [InlineData("0", false)]
    [InlineData("0.00E+00", false)]
    [InlineData("#,##0\\ \"d\"", false)]
    [InlineData("#,##0 \"dd/mm\"", false)]
    [InlineData("[Red]#,##0;[Blue]-#,##0", false)]
    [InlineData("[$₫-42A] #,##0", false)]
    [InlineData("_(* #,##0_)", false)]
    [InlineData("@", false)]
    [InlineData("[unclosed", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsDateFormatCode_Code_ReturnsExpected(string? code, bool expected)
    {
        Assert.Equal(expected, DateStyles.IsDateFormatCode(code));
    }
}
