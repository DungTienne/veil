using Veil.Core.Model;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Redaction;

public sealed class RedactionStrategiesTests
{
    private static string Replace(RedactionOptions options, FindingKind kind, string value, PseudonymMap? map = null) =>
        RedactionStrategies.Create(options).Replace(RedactionTestData.Finding(kind, value), map ?? new PseudonymMap(new Random(1)));

    [Theory]
    [InlineData(RedactionMethod.Remove)]
    [InlineData(RedactionMethod.MaskAll)]
    [InlineData(RedactionMethod.MaskPartial)]
    [InlineData(RedactionMethod.Label)]
    [InlineData(RedactionMethod.Pseudonym)]
    [InlineData(RedactionMethod.Fake)]
    public void Create_EachMethod_ReturnsStrategyForThatMethod(RedactionMethod method)
    {
        var strategy = RedactionStrategies.Create(new RedactionOptions(method));

        Assert.Equal(method, strategy.Method);
    }

    [Fact]
    public void Create_UnknownMethod_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RedactionStrategies.Create(new RedactionOptions((RedactionMethod)99)));
    }

    [Fact]
    public void Create_NullOptions_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => RedactionStrategies.Create(null!));
    }

    [Theory]
    [InlineData(RedactionMethod.Remove)]
    [InlineData(RedactionMethod.MaskAll)]
    [InlineData(RedactionMethod.MaskPartial)]
    [InlineData(RedactionMethod.Label)]
    [InlineData(RedactionMethod.Pseudonym)]
    [InlineData(RedactionMethod.Fake)]
    public void Replace_NullFinding_Throws(RedactionMethod method)
    {
        var strategy = RedactionStrategies.Create(new RedactionOptions(method));

        Assert.Throws<ArgumentNullException>(() => strategy.Replace(null!, new PseudonymMap()));
    }

    [Theory]
    [InlineData(RedactionMethod.Pseudonym)]
    [InlineData(RedactionMethod.Fake)]
    public void Replace_MethodNeedingTheMapWithoutOne_Throws(RedactionMethod method)
    {
        var strategy = RedactionStrategies.Create(new RedactionOptions(method));
        var finding = RedactionTestData.Finding(FindingKind.Phone, "0912345678");

        Assert.Throws<ArgumentNullException>(() => strategy.Replace(finding, null!));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "0912345678")]
    [InlineData(FindingKind.Email, "nguyen@gmail.com")]
    [InlineData(FindingKind.Custom, "")]
    public void Replace_Remove_ReturnsEmpty(FindingKind kind, string value)
    {
        Assert.Equal(string.Empty, Replace(new RedactionOptions(RedactionMethod.Remove), kind, value));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "0912345678", "**********")]
    [InlineData(FindingKind.Phone, "0912 345 678", "**** *** ***")]
    [InlineData(FindingKind.Phone, "+84 912 345 678", "+** *** *** ***")]
    [InlineData(FindingKind.Phone, "0912.345.678", "****.***.***")]
    [InlineData(FindingKind.Email, "nguyen@gmail.com", "******@*****.***")]
    [InlineData(FindingKind.CitizenId, "079095123456", "************")]
    [InlineData(FindingKind.LegacyId, "123 456 789", "*** *** ***")]
    [InlineData(FindingKind.Custom, "KH-1234", "**-****")]
    public void Replace_MaskAll_MasksEveryLetterAndDigit(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, Replace(new RedactionOptions(RedactionMethod.MaskAll), kind, value));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "0912345678", "091****678")]
    [InlineData(FindingKind.Phone, "0912 345 678", "091* *** 678")]
    [InlineData(FindingKind.Email, "nguyen@gmail.com", "n*****@gmail.com")]
    [InlineData(FindingKind.CitizenId, "079095123789", "*********789")]
    [InlineData(FindingKind.LegacyId, "123456789", "******789")]
    [InlineData(FindingKind.Custom, "KH-123456", "K*-*****6")]
    public void Replace_MaskPartial_KeepsWhatTheKindAllows(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, Replace(new RedactionOptions(RedactionMethod.MaskPartial), kind, value));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "SĐT")]
    [InlineData(FindingKind.Email, "EMAIL")]
    [InlineData(FindingKind.CitizenId, "CCCD")]
    [InlineData(FindingKind.LegacyId, "CMND")]
    [InlineData(FindingKind.Custom, "DỮ_LIỆU")]
    public void Replace_LabelWithoutCustomLabel_UsesDefaultOfTheKind(FindingKind kind, string expectedLabel)
    {
        Assert.Equal($"[{expectedLabel}]", Replace(new RedactionOptions(RedactionMethod.Label), kind, "any value"));
    }

    [Theory]
    [InlineData("KHACH_HANG", "[KHACH_HANG]")]
    [InlineData("  Mã khách  ", "[Mã khách]")]
    [InlineData("", "[SĐT]")]
    [InlineData("   ", "[SĐT]")]
    [InlineData(null, "[SĐT]")]
    public void Replace_Label_UsesTheRuleLabelOrFallsBackToDefault(string? label, string expected)
    {
        Assert.Equal(expected, Replace(new RedactionOptions(RedactionMethod.Label, label), FindingKind.Phone, "0912345678"));
    }

    [Fact]
    public void Replace_Pseudonym_NumbersByLabelAndReusesForSameValue()
    {
        var map = new PseudonymMap();
        var options = new RedactionOptions(RedactionMethod.Pseudonym);

        Assert.Equal("[SĐT_001]", Replace(options, FindingKind.Phone, "0912 345 678", map));
        Assert.Equal("[SĐT_002]", Replace(options, FindingKind.Phone, "0387654321", map));
        Assert.Equal("[SĐT_001]", Replace(options, FindingKind.Phone, "+84912345678", map));
        Assert.Equal("[EMAIL_001]", Replace(options, FindingKind.Email, "a@x.com", map));
        Assert.Equal("[CCCD_001]", Replace(options, FindingKind.CitizenId, "079095123456", map));
        Assert.Equal("[CMND_001]", Replace(options, FindingKind.LegacyId, "123456789", map));
        Assert.Equal("[DỮ_LIỆU_001]", Replace(options, FindingKind.Custom, "secret", map));
    }

    [Fact]
    public void Replace_PseudonymWithRuleLabel_UsesThatLabel()
    {
        var map = new PseudonymMap();
        var options = new RedactionOptions(RedactionMethod.Pseudonym, "KHACH_HANG");

        Assert.Equal("[KHACH_HANG_001]", Replace(options, FindingKind.Custom, "Công ty A", map));
        Assert.Equal("[KHACH_HANG_002]", Replace(options, FindingKind.Custom, "Công ty B", map));
        Assert.Equal("[KHACH_HANG_001]", Replace(options, FindingKind.Custom, "CÔNG TY A", map));
    }

    [Fact]
    public void Replace_Fake_ReturnsConsistentFakeFromTheMap()
    {
        var map = new PseudonymMap(new Random(5));
        var options = new RedactionOptions(RedactionMethod.Fake);

        string first = Replace(options, FindingKind.Phone, "0912345678", map);
        string second = Replace(options, FindingKind.Phone, "0912345678", map);

        Assert.Equal(first, second);
        Assert.NotEqual("0912345678", first);
        Assert.True(map.IsGenerated(first));
    }
}
