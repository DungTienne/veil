using Veil.Core.Detection;
using Xunit;

namespace Veil.Core.Tests.Detection;

public sealed class VietnamDateTests
{
    private static readonly DetectionTestData.FixedTimeProvider _clock =
        new(new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData("05/03/1990", 1990, 3, 5)]
    [InlineData("5/3/1990", 1990, 3, 5)]
    [InlineData("5-3-1990", 1990, 3, 5)]
    [InlineData("05.03.1990", 1990, 3, 5)]
    [InlineData("05 / 03 / 1990", 1990, 3, 5)]
    [InlineData("1990-03-05", 1990, 3, 5)]
    [InlineData("1990/3/5", 1990, 3, 5)]
    [InlineData("29/02/2000", 2000, 2, 29)]
    [InlineData("ngày 05 tháng 3 năm 1990", 1990, 3, 5)]
    [InlineData("Ngày 5 Tháng 03 Năm 1990", 1990, 3, 5)]
    [InlineData("ngay 05 thang 3 nam 1990", 1990, 3, 5)]
    [InlineData("05 tháng 3 năm 1990", 1990, 3, 5)]
    [InlineData("  05/03/1990  ", 1990, 3, 5)]
    [InlineData("1990", 1990, 0, 0)]
    [InlineData("1900", 1900, 0, 0)]
    public void TryParse_ValidDate_ReturnsItsParts(string text, int year, int month, int day)
    {
        Assert.True(VietnamDate.TryParse(text, _clock, out int actualYear, out int actualMonth, out int actualDay));
        Assert.Equal((year, month, day), (actualYear, actualMonth, actualDay));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("31/02/1990")]
    [InlineData("29/02/1999")]
    [InlineData("32/01/1990")]
    [InlineData("00/01/1990")]
    [InlineData("10/13/1990")]
    [InlineData("10/00/1990")]
    [InlineData("05/03/1899")]
    [InlineData("1899")]
    [InlineData("05/03/90")]
    [InlineData("05/03-1990")] // Mixed separators
    [InlineData("05/03/1990 abc")]
    [InlineData("sinh 05/03/1990")]
    [InlineData("05/03/1990/12")]
    [InlineData("05/03")]
    [InlineData("1990-03-05-07")]
    [InlineData("990")]
    [InlineData("19900")]
    [InlineData("năm 1990")]
    [InlineData("05 tháng 3 1990")]
    [InlineData("12:30:45")]
    [InlineData("1.2.3.4")]
    [InlineData("ngày 05 tháng 3 năm 90")]
    public void TryParse_NotADate_ReturnsFalse(string text)
    {
        Assert.False(VietnamDate.TryParse(text, _clock, out int year, out int month, out int day));
        Assert.Equal((0, 0, 0), (year, month, day));
    }

    [Theory]
    [InlineData("16/06/2026")]
    [InlineData("2026-12-31")]
    [InlineData("2027")]
    [InlineData("01/01/2030")]
    public void TryParse_DateInTheFuture_ReturnsFalse(string text)
    {
        Assert.False(VietnamDate.TryParse(text, _clock, out _, out _, out _));
    }

    [Theory]
    [InlineData("15/06/2026")]
    [InlineData("14/06/2026")]
    [InlineData("01/01/2026")]
    [InlineData("2026")]
    public void TryParse_DateUpToToday_ReturnsTrue(string text)
    {
        Assert.True(VietnamDate.TryParse(text, _clock, out _, out _, out _));
    }

    [Fact]
    public void TryParse_NoClock_DoesNotCheckTheFuture()
    {
        Assert.True(VietnamDate.TryParse("01/01/2090", timeProvider: null, out int year, out _, out _));
        Assert.Equal(2090, year);
    }

    [Theory]
    [InlineData("05/03/1990", "1990-03-05")]
    [InlineData("5-3-1990", "1990-03-05")]
    [InlineData("1990-03-05", "1990-03-05")]
    [InlineData("ngày 05 tháng 3 năm 1990", "1990-03-05")]
    [InlineData("1990", "1990")]
    public void TryGetKey_ValidDate_ReturnsNormalizedKey(string text, string expected)
    {
        Assert.True(VietnamDate.TryGetKey(text, out string key));
        Assert.Equal(expected, key);
    }

    [Fact]
    public void TryGetKey_NotADate_ReturnsFalseAndEmptyKey()
    {
        Assert.False(VietnamDate.TryGetKey("hello", out string key));
        Assert.Equal(string.Empty, key);
    }
}
