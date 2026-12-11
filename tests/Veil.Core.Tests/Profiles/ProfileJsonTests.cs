using System.Text.Json;
using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Profiles;

public sealed class ProfileJsonTests
{
    private static Profile CreateProfileWithAllRuleTypes() => new(
        "Test profile",
        [
            new BuiltInRule("b", "Phone", true, new RedactionOptions(RedactionMethod.Pseudonym, "SĐT"), FindingKind.Phone),
            new KeywordRule("k", "Keywords", true, new RedactionOptions(RedactionMethod.Label, "SECRET"), ["alpha", "beta"], true, false),
            new PatternRule("p", "Pattern", false, new RedactionOptions(RedactionMethod.MaskPartial), "AA-####", false),
            new ColumnRule("c", "Column", true, new RedactionOptions(RedactionMethod.Remove), "Lương"),
            new RowConditionRule("r", "Row", true, new RedactionOptions(RedactionMethod.Fake), "Phòng", "Kế toán"),
            new LabelRule("l", "Label", true, new RedactionOptions(RedactionMethod.MaskAll), ["Họ tên", "Tên"], LabelValueEnd.WordCount, 4),
        ],
        [new AllowlistEntry("1900 1234", "Hotline"), new AllowlistEntry("info@example.com")]);

    private static string Serialize(Profile profile) =>
        JsonSerializer.Serialize(profile, ProfileJsonContext.Default.Profile);

    private static Profile Deserialize(string json) =>
        JsonSerializer.Deserialize(json, ProfileJsonContext.Default.Profile)!;

    [Fact]
    public void RoundTrip_AllRuleTypes_PreservesContent()
    {
        var original = CreateProfileWithAllRuleTypes();

        var restored = Deserialize(Serialize(original));

        // Records compare lists by reference, so compare the serialized form and the rule types instead.
        Assert.Equal(Serialize(original), Serialize(restored));
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.SchemaVersion, restored.SchemaVersion);
        Assert.Equal(original.Rules.Select(rule => rule.GetType()), restored.Rules.Select(rule => rule.GetType()));
        Assert.Equal(original.Allowlist, restored.Allowlist);
    }

    [Fact]
    public void RoundTrip_AllRuleTypes_PreservesRuleDetails()
    {
        var restored = Deserialize(Serialize(CreateProfileWithAllRuleTypes()));

        var keyword = Assert.IsType<KeywordRule>(restored.Rules[1]);
        Assert.Equal(["alpha", "beta"], keyword.Values);
        Assert.True(keyword.CaseSensitive);
        Assert.False(keyword.WholeWord);

        var label = Assert.IsType<LabelRule>(restored.Rules[5]);
        Assert.Equal(LabelValueEnd.WordCount, label.End);
        Assert.Equal(4, label.WordCount);
        Assert.Equal(["Họ tên", "Tên"], label.Labels);
    }

    [Fact]
    public void Serialize_AllRuleTypes_WritesTypeDiscriminators()
    {
        var json = Serialize(CreateProfileWithAllRuleTypes());

        foreach (var discriminator in new[] { "builtIn", "keyword", "pattern", "column", "rowCondition", "label" })
        {
            Assert.Contains($"\"type\": \"{discriminator}\"", json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Serialize_Enums_WritesStrings()
    {
        var json = Serialize(CreateProfileWithAllRuleTypes());

        Assert.Contains("\"method\": \"Pseudonym\"", json, StringComparison.Ordinal);
        Assert.Contains("\"kind\": \"Phone\"", json, StringComparison.Ordinal);
        Assert.Contains("\"end\": \"WordCount\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void RoundTrip_VietnameseLabel_KeepsDiacritics()
    {
        var restored = Deserialize(Serialize(DefaultProfile.Create("Mặc định")));

        Assert.Equal("Mặc định", restored.Name);
        var phone = Assert.IsType<BuiltInRule>(restored.Rules[0]);
        Assert.Equal("SĐT", phone.Redaction.Label);
    }

    [Fact]
    public void Deserialize_DefaultProfile_ReturnsEquivalentProfile()
    {
        var original = DefaultProfile.Create("Default");

        var restored = Deserialize(Serialize(original));

        Assert.Equivalent(original, restored, strict: true);
    }
}
