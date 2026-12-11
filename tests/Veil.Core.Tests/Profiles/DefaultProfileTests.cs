using Veil.Core.Model;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.Core.Tests.Profiles;

public sealed class DefaultProfileTests
{
    [Fact]
    public void Create_Name_UsesGivenNameAndCurrentSchemaVersion()
    {
        var profile = DefaultProfile.Create("Default");

        Assert.Equal("Default", profile.Name);
        Assert.Equal(Profile.CurrentSchemaVersion, profile.SchemaVersion);
        Assert.Empty(profile.Allowlist);
    }

    [Fact]
    public void Create_NullName_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => DefaultProfile.Create(null!));
    }

    [Fact]
    public void Create_Default_ReturnsFourEnabledBuiltInRules()
    {
        var profile = DefaultProfile.Create("Default");

        Assert.Equal(4, profile.Rules.Count);
        Assert.All(profile.Rules, rule =>
        {
            Assert.IsType<BuiltInRule>(rule);
            Assert.True(rule.Enabled);
        });
    }

    [Theory]
    [InlineData("builtin.phone", FindingKind.Phone, RedactionMethod.Pseudonym, "SĐT")]
    [InlineData("builtin.email", FindingKind.Email, RedactionMethod.Pseudonym, "EMAIL")]
    [InlineData("builtin.citizen-id", FindingKind.CitizenId, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.legacy-id", FindingKind.LegacyId, RedactionMethod.MaskAll, null)]
    public void Create_Default_RuleHasExpectedRedaction(
        string id,
        FindingKind kind,
        RedactionMethod method,
        string? label)
    {
        var profile = DefaultProfile.Create("Default");

        var rule = Assert.IsType<BuiltInRule>(Assert.Single(profile.Rules, r => r.Id == id));
        Assert.Equal(kind, rule.Kind);
        Assert.Equal(kind.ToString(), rule.Name);
        Assert.Equal(method, rule.Redaction.Method);
        Assert.Equal(label, rule.Redaction.Label);
    }
}
