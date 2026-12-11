using Veil.Core.Metadata;
using Xunit;

namespace Veil.Core.Tests.Metadata;

public sealed class AuthorAliasesTests
{
    [Fact]
    public void NameFor_NewNames_AreNumberedInTheOrderTheyAppear()
    {
        var aliases = new AuthorAliases();

        Assert.Equal("Tác giả 1", aliases.NameFor("Nguyễn Văn An"));
        Assert.Equal("Tác giả 2", aliases.NameFor("Trần Thị Bình"));
        Assert.Equal("Tác giả 3", aliases.NameFor("Lê Văn Cường"));
    }

    [Theory]
    [InlineData("nguyễn văn an")]
    [InlineData("NGUYỄN VĂN AN")]
    [InlineData("  Nguyen   Van An ")]
    [InlineData("NGUYEN VAN AN")]
    public void NameFor_SameNameWrittenAnotherWay_GetsTheSameNumber(string spelling)
    {
        var aliases = new AuthorAliases();
        _ = aliases.NameFor("Trần Thị Bình");
        string first = aliases.NameFor("Nguyễn Văn An");

        Assert.Equal(first, aliases.NameFor(spelling));
        Assert.Equal("Tác giả 2", first);
    }

    [Fact]
    public void InitialsFor_FollowTheNumberOfTheName()
    {
        var aliases = new AuthorAliases();
        _ = aliases.NameFor("An");

        Assert.Equal("TG2", aliases.InitialsFor("Bình"));
        Assert.Equal("Tác giả 2", aliases.NameFor("Bình"));
        Assert.Equal("TG1", aliases.InitialsFor("an"));
    }

    [Fact]
    public void NameFor_TwoInstances_NumberIndependently()
    {
        var first = new AuthorAliases();
        var second = new AuthorAliases();
        _ = first.NameFor("An");

        Assert.Equal("Tác giả 1", second.NameFor("Bình"));
    }
}
