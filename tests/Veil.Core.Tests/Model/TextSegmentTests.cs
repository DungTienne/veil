using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Model;

public sealed class TextSegmentTests
{
    private static readonly TextLocation _location = new("doc", 0);

    [Fact]
    public void Equals_RowsWithTheSameCells_AreEqual()
    {
        var first = new TextSegment(_location, "An", "Name", [new RowCell("Name", "An")]);
        var second = new TextSegment(_location, "An", "Name", new List<RowCell> { new("Name", "An") });

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Equals_SameRowInstance_IsEqual()
    {
        RowCell[] row = [new("Name", "An")];

        Assert.Equal(new TextSegment(_location, "An", "Name", row), new TextSegment(_location, "An", "Name", row));
    }

    [Fact]
    public void Equals_RowsWithDifferentCells_AreNotEqual()
    {
        var first = new TextSegment(_location, "An", "Name", [new RowCell("Name", "An")]);

        Assert.NotEqual(first, first with { Row = [new RowCell("Name", "Binh")] });
        Assert.NotEqual(first, first with { Row = [new RowCell("Name", "An"), new RowCell("Type", "x")] });
    }

    [Fact]
    public void Equals_OneRowIsNull_AreNotEqual()
    {
        var first = new TextSegment(_location, "An", "Name", [new RowCell("Name", "An")]);

        Assert.NotEqual(first, first with { Row = null });
        Assert.NotEqual(first with { Row = null }, first);
        Assert.Equal(first with { Row = null }, first with { Row = null });
    }

    [Fact]
    public void Equals_OtherMembersDiffer_AreNotEqual()
    {
        var segment = new TextSegment(_location, "An", "Name");

        Assert.NotEqual(segment, segment with { Text = "Binh" });
        Assert.NotEqual(segment, segment with { Context = "Other" });
        Assert.NotEqual(segment, segment with { Location = new TextLocation("doc", 1) });
        Assert.False(segment.Equals(null));
    }
}
