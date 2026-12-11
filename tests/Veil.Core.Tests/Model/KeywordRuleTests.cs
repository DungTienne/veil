using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Model;

public sealed class KeywordRuleTests
{
    [Fact]
    public void Constructor_OptionalArguments_DefaultsToCaseInsensitiveWholeWord()
    {
        var rule = new KeywordRule("kw", "Keywords", true, new RedactionOptions(RedactionMethod.MaskAll), ["secret"]);

        Assert.False(rule.CaseSensitive);
        Assert.True(rule.WholeWord);
    }
}
