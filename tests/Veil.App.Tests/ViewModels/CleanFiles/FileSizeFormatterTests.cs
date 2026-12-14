using Veil.App.ViewModels;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>Sizes and counts are written the Vietnamese way: decimal comma, dot between thousands.</summary>
public sealed class FileSizeFormatterTests
{
    [Theory]
    [InlineData(-5, "0 B")]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1,0 KB")]
    [InlineData(1536, "1,5 KB")]
    [InlineData(10_240, "10 KB")]
    [InlineData(9_000, "8,8 KB")]
    [InlineData(2_202_009, "2,1 MB")]
    [InlineData(90_177_536, "86 MB")]
    [InlineData(1_073_741_824, "1,0 GB")]
    [InlineData(5_368_709_120, "5,0 GB")]
    [InlineData(1_048_550, "1,0 MB")]
    [InlineData(10_995_116_277_760, "10240 GB")]
    public void Format_PicksTheUnitAndTheDecimals(long bytes, string expected) =>
        Assert.Equal(expected, FileSizeFormatter.Format(bytes));

    [Theory]
    [InlineData(0, "0")]
    [InlineData(999, "999")]
    [InlineData(8412, "8.412")]
    [InlineData(1_234_567, "1.234.567")]
    public void FormatCount_UsesTheDotAsThousandsSeparator(int value, string expected) =>
        Assert.Equal(expected, FileSizeFormatter.FormatCount(value));
}
