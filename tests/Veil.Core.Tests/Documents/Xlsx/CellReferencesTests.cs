using Veil.Core.Documents.Xlsx;
using Xunit;

namespace Veil.Core.Tests.Documents.Xlsx;

public sealed class CellReferencesTests
{
    [Theory]
    [InlineData("A1", 0, 1)]
    [InlineData("Z9", 25, 9)]
    [InlineData("AA10", 26, 10)]
    [InlineData("AB12", 27, 12)]
    [InlineData("$C$4", 2, 4)]
    [InlineData("XFD1048576", 16383, 1048576)]
    [InlineData("b2", 1, 2)]
    public void TryParse_ValidReference_ReturnsColumnAndRow(string reference, int column, int row)
    {
        Assert.True(CellReferences.TryParse(reference, out int actualColumn, out int actualRow));
        Assert.Equal(column, actualColumn);
        Assert.Equal(row, actualRow);
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("12")]
    [InlineData("A0")]
    [InlineData("A1B")]
    [InlineData("A-1")]
    [InlineData("AAAA1")]
    [InlineData("XFE1")]
    [InlineData("A99999999999")]
    public void TryParse_Malformed_ReturnsFalse(string reference)
    {
        Assert.False(CellReferences.TryParse(reference, out _, out _));
    }

    [Theory]
    [InlineData(0, 1, "A1")]
    [InlineData(25, 9, "Z9")]
    [InlineData(26, 10, "AA10")]
    [InlineData(27, 12, "AB12")]
    [InlineData(16383, 5, "XFD5")]
    public void Build_ColumnAndRow_ReturnsReference(int column, int row, string expected)
    {
        Assert.Equal(expected, CellReferences.Build(column, row));
    }
}
