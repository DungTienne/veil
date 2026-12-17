using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

public sealed class OverlapResolverTests
{
    private const string Text = "0123456789abcdefghij0123456789";

    private static List<Finding> Resolve(params Finding[] findings) =>
        OverlapResolver.Resolve(Text, [.. findings], PipelineTestData.Order("r1", "r2", "r3"));

    [Fact]
    public void Resolve_NoFindings_ReturnsEmpty()
    {
        Assert.Empty(Resolve());
    }

    [Fact]
    public void Resolve_SingleFinding_ReturnsIt()
    {
        var finding = PipelineTestData.Finding(2, 3);

        Assert.Same(finding, Assert.Single(Resolve(finding)));
    }

    [Fact]
    public void Resolve_NoOverlap_KeepsEveryFindingSortedByStart()
    {
        var late = PipelineTestData.Finding(10, 3, "r2");
        var early = PipelineTestData.Finding(0, 3, "r1");
        var touching = PipelineTestData.Finding(3, 2, "r3");

        var result = Resolve(late, early, touching);

        Assert.Equal([early, touching, late], result);
    }

    [Fact]
    public void Resolve_SpanInsideAnother_DropsTheInnerOne()
    {
        var outer = PipelineTestData.Finding(2, 10, "r1", FindingKind.Phone);
        var inner = PipelineTestData.Finding(4, 3, "r2", FindingKind.Email);

        Assert.Same(outer, Assert.Single(Resolve(inner, outer)));
    }

    [Theory]
    [InlineData(2, 5)]
    [InlineData(5, 5)]
    [InlineData(7, 3)]
    public void Resolve_SpanInsideAnotherSharingAnEdge_DropsTheInnerOne(int innerStart, int innerLength)
    {
        var outer = PipelineTestData.Finding(2, 8, "r2");
        var inner = PipelineTestData.Finding(innerStart, innerLength, "r1", confidence: Confidence.High);

        Assert.Same(outer, Assert.Single(Resolve(inner, outer)));
    }

    [Fact]
    public void Resolve_PartialOverlap_MergesIntoOneSpanOfTheLongerKind()
    {
        var shorter = PipelineTestData.Finding(0, 6, "r1", FindingKind.Phone, value: "012345");
        var longer = PipelineTestData.Finding(4, 10, "r2", FindingKind.Email, Confidence.Medium, "456789abcd");

        var merged = Assert.Single(Resolve(shorter, longer));

        Assert.Equal(0, merged.Start);
        Assert.Equal(14, merged.Length);
        Assert.Equal("0123456789abcd", merged.Value);
        Assert.Equal(FindingKind.Email, merged.Kind);
        Assert.Equal("r2", merged.RuleId);
        Assert.Equal(Confidence.Medium, merged.Confidence);
        Assert.Equal(longer.Location, merged.Location);
    }

    [Fact]
    public void Resolve_PartialOverlapWhereTheEarlierIsLonger_UsesTheEarlierKind()
    {
        var earlier = PipelineTestData.Finding(0, 8, "r1", FindingKind.Phone);
        var later = PipelineTestData.Finding(6, 4, "r2", FindingKind.Email);

        var merged = Assert.Single(Resolve(earlier, later));

        Assert.Equal((0, 10), (merged.Start, merged.Length));
        Assert.Equal(FindingKind.Phone, merged.Kind);
        Assert.Equal("r1", merged.RuleId);
        Assert.Equal("0123456789", merged.Value);
    }

    [Fact]
    public void Resolve_ChainOfThreeOverlappingSpans_BecomesOne()
    {
        var first = PipelineTestData.Finding(0, 10, "r1", FindingKind.Phone);
        var second = PipelineTestData.Finding(8, 12, "r2", FindingKind.Email);
        var third = PipelineTestData.Finding(18, 4, "r3", FindingKind.Custom);

        var merged = Assert.Single(Resolve(third, first, second));

        Assert.Equal((0, 22), (merged.Start, merged.Length));
        Assert.Equal(Text[..22], merged.Value);
        Assert.Equal(FindingKind.Email, merged.Kind);
        Assert.Equal("r2", merged.RuleId);
    }

    [Fact]
    public void Resolve_OverlapsInSeparateClusters_ResolvesEachOnItsOwn()
    {
        var a1 = PipelineTestData.Finding(0, 5, "r1", FindingKind.Phone);
        var a2 = PipelineTestData.Finding(3, 4, "r2", FindingKind.Email);
        var b1 = PipelineTestData.Finding(20, 6, "r1", FindingKind.Phone);
        var b2 = PipelineTestData.Finding(22, 2, "r2", FindingKind.Email);

        var result = Resolve(b2, a2, b1, a1);

        Assert.Equal(2, result.Count);
        Assert.Equal((0, 7, FindingKind.Phone), (result[0].Start, result[0].Length, result[0].Kind));
        Assert.Same(b1, result[1]);
    }

    [Fact]
    public void Resolve_ExactTie_PrefersHighConfidence()
    {
        var medium = PipelineTestData.Finding(2, 5, "r1", confidence: Confidence.Medium);
        var high = PipelineTestData.Finding(2, 5, "r2", confidence: Confidence.High);

        Assert.Same(high, Assert.Single(Resolve(medium, high)));
        Assert.Same(high, Assert.Single(Resolve(high, medium)));
    }

    [Fact]
    public void Resolve_ExactTieWithSameConfidence_PrefersTheEarlierRuleInTheProfile()
    {
        var later = PipelineTestData.Finding(2, 5, "r2");
        var earlier = PipelineTestData.Finding(2, 5, "r1");

        Assert.Same(earlier, Assert.Single(Resolve(later, earlier)));
        Assert.Same(earlier, Assert.Single(Resolve(earlier, later)));
    }

    [Fact]
    public void Resolve_ExactTieWithConfidenceBeatingRuleOrder_PrefersConfidence()
    {
        var earlierMedium = PipelineTestData.Finding(2, 5, "r1", confidence: Confidence.Medium);
        var laterHigh = PipelineTestData.Finding(2, 5, "r3", confidence: Confidence.High);

        Assert.Same(laterHigh, Assert.Single(Resolve(earlierMedium, laterHigh)));
    }

    [Fact]
    public void Resolve_ExactTieWithUnknownRule_RulesInTheProfileComeFirst()
    {
        var unknown = PipelineTestData.Finding(2, 5, "not-in-profile");
        var known = PipelineTestData.Finding(2, 5, "r3");
        var noRule = PipelineTestData.Finding(2, 5, ruleId: null);

        Assert.Same(known, Assert.Single(Resolve(unknown, noRule, known)));
    }

    [Fact]
    public void Resolve_LongerSpanWinsEvenWithLowerConfidence()
    {
        var shortHigh = PipelineTestData.Finding(2, 3, "r1", confidence: Confidence.High);
        var longMedium = PipelineTestData.Finding(2, 6, "r2", confidence: Confidence.Medium);

        Assert.Same(longMedium, Assert.Single(Resolve(shortHigh, longMedium)));
    }

    [Fact]
    public void Resolve_PartialOverlap_KeepsTheEvidenceOfTheLongerSpan()
    {
        var shorter = PipelineTestData.Finding(0, 6, "r1", FindingKind.Phone) with { Evidence = FindingEvidence.Format };
        var longer = PipelineTestData.Finding(4, 10, "r2") with { Evidence = FindingEvidence.CustomRule };

        var merged = Assert.Single(Resolve(shorter, longer));

        Assert.Equal(FindingEvidence.CustomRule, merged.Evidence);
    }

    [Fact]
    public void Resolve_PartialOverlapWhereTheEarlierIsLonger_KeepsTheEarlierEvidence()
    {
        var earlier = PipelineTestData.Finding(0, 8, "r1", FindingKind.Phone) with { Evidence = FindingEvidence.Format | FindingEvidence.ContextKeyword };
        var later = PipelineTestData.Finding(6, 4, "r2") with { Evidence = FindingEvidence.CustomRule };

        var merged = Assert.Single(Resolve(earlier, later));

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, merged.Evidence);
    }

    [Fact]
    public void Resolve_SpanInsideAnother_KeepsTheEvidenceOfTheOuterOne()
    {
        var outer = PipelineTestData.Finding(2, 10, "r1") with { Evidence = FindingEvidence.CustomRule | FindingEvidence.ColumnHeader };
        var inner = PipelineTestData.Finding(4, 3, "r2") with { Evidence = FindingEvidence.Format };

        Assert.Equal(FindingEvidence.CustomRule | FindingEvidence.ColumnHeader, Assert.Single(Resolve(inner, outer)).Evidence);
    }

    [Fact]
    public void Resolve_ExactTie_KeepsTheEvidenceOfTheKeptFinding()
    {
        var medium = PipelineTestData.Finding(2, 5, "r1", confidence: Confidence.Medium) with { Evidence = FindingEvidence.Format };
        var high = PipelineTestData.Finding(2, 5, "r2", confidence: Confidence.High) with { Evidence = FindingEvidence.Format | FindingEvidence.ColumnHeader };

        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, Assert.Single(Resolve(medium, high)).Evidence);
    }

    [Fact]
    public void Resolve_NullArguments_Throw()
    {
        var order = PipelineTestData.Order();

        Assert.Throws<ArgumentNullException>(() => OverlapResolver.Resolve(null!, [], order));
        Assert.Throws<ArgumentNullException>(() => OverlapResolver.Resolve(Text, null!, order));
        Assert.Throws<ArgumentNullException>(() => OverlapResolver.Resolve(Text, [], null!));
    }

    [Theory]
    [InlineData(FindingEvidence.ContextKeyword)]
    [InlineData(FindingEvidence.ColumnHeader)]
    [InlineData(FindingEvidence.Format | FindingEvidence.ContextKeyword)]
    public void Resolve_ExactTieWhereOnlyOneHasAKeyword_KeywordWins(FindingEvidence keywordEvidence)
    {
        var plain = PipelineTestData.Finding(2, 5, "r1", FindingKind.CitizenId) with { Evidence = FindingEvidence.Format };
        var withKeyword = PipelineTestData.Finding(2, 5, "r2", FindingKind.TaxCode) with { Evidence = keywordEvidence };

        Assert.Same(withKeyword, Assert.Single(Resolve(plain, withKeyword)));
        Assert.Same(withKeyword, Assert.Single(Resolve(withKeyword, plain)));
    }

    [Fact]
    public void Resolve_ExactTieWhereTheKeywordFindingIsOnlyMedium_KeywordStillBeatsHighConfidence()
    {
        var high = PipelineTestData.Finding(2, 5, "r1", confidence: Confidence.High) with { Evidence = FindingEvidence.Format };
        var mediumWithKeyword = PipelineTestData.Finding(2, 5, "r3", confidence: Confidence.Medium) with { Evidence = FindingEvidence.ContextKeyword };

        Assert.Same(mediumWithKeyword, Assert.Single(Resolve(high, mediumWithKeyword)));
    }

    [Fact]
    public void Resolve_ExactTieWhereBothHaveAKeyword_FallsBackToConfidenceThenRuleOrder()
    {
        var mediumEarly = PipelineTestData.Finding(2, 5, "r1", confidence: Confidence.Medium) with { Evidence = FindingEvidence.ContextKeyword };
        var highLate = PipelineTestData.Finding(2, 5, "r3", confidence: Confidence.High) with { Evidence = FindingEvidence.ColumnHeader };
        var highEarly = PipelineTestData.Finding(2, 5, "r2", confidence: Confidence.High) with { Evidence = FindingEvidence.ContextKeyword };

        Assert.Same(highLate, Assert.Single(Resolve(mediumEarly, highLate)));
        Assert.Same(highEarly, Assert.Single(Resolve(highLate, highEarly)));
    }

    [Fact]
    public void Resolve_ExactTieWhereNeitherHasAKeyword_KeepsTheOldRules()
    {
        var medium = PipelineTestData.Finding(2, 5, "r1", confidence: Confidence.Medium) with { Evidence = FindingEvidence.Format };
        var high = PipelineTestData.Finding(2, 5, "r2", confidence: Confidence.High) with { Evidence = FindingEvidence.Format | FindingEvidence.CustomRule };

        Assert.Same(high, Assert.Single(Resolve(medium, high)));
    }

    [Fact]
    public void Resolve_KeywordDoesNotBeatALongerSpan()
    {
        var longPlain = PipelineTestData.Finding(2, 8, "r2") with { Evidence = FindingEvidence.Format };
        var shortWithKeyword = PipelineTestData.Finding(2, 5, "r1") with { Evidence = FindingEvidence.ContextKeyword };

        Assert.Same(longPlain, Assert.Single(Resolve(shortWithKeyword, longPlain)));
    }

    [Fact]
    public void Resolve_PartialOverlapOfDifferentLengths_StillUsesTheLongerSpanEvenWithoutKeyword()
    {
        var shorter = PipelineTestData.Finding(0, 6, "r1", FindingKind.Phone) with { Evidence = FindingEvidence.ContextKeyword };
        var longer = PipelineTestData.Finding(4, 10, "r2", FindingKind.Email) with { Evidence = FindingEvidence.Format };

        var merged = Assert.Single(Resolve(shorter, longer));

        Assert.Equal(FindingKind.Email, merged.Kind);
        Assert.Equal((0, 14), (merged.Start, merged.Length));
    }
}
