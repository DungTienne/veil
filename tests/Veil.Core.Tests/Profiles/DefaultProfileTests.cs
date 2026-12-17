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
    public void Create_Default_ReturnsOneEnabledBuiltInRulePerKindInDisplayOrder()
    {
        var profile = DefaultProfile.Create("Default");

        Assert.Equal(16, profile.Rules.Count);
        Assert.All(profile.Rules, rule =>
        {
            Assert.IsType<BuiltInRule>(rule);
            Assert.True(rule.Enabled);
        });
        Assert.Equal(FindingKinds.BuiltInOrder, profile.Rules.Cast<BuiltInRule>().Select(rule => rule.Kind));
        Assert.Equal(profile.Rules.Count, profile.Rules.Select(rule => rule.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("builtin.phone", FindingKind.Phone, RedactionMethod.Pseudonym, "SĐT")]
    [InlineData("builtin.email", FindingKind.Email, RedactionMethod.Pseudonym, "EMAIL")]
    [InlineData("builtin.citizen-id", FindingKind.CitizenId, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.legacy-id", FindingKind.LegacyId, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.passport", FindingKind.Passport, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.driver-license", FindingKind.DriverLicense, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.tax-code", FindingKind.TaxCode, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.social-insurance", FindingKind.SocialInsurance, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.health-insurance", FindingKind.HealthInsurance, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.bank-account", FindingKind.BankAccount, RedactionMethod.Pseudonym, "STK")]
    [InlineData("builtin.payment-card", FindingKind.PaymentCard, RedactionMethod.Pseudonym, "THẺ")]
    [InlineData("builtin.date-of-birth", FindingKind.DateOfBirth, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.license-plate", FindingKind.LicensePlate, RedactionMethod.MaskAll, null)]
    [InlineData("builtin.ip-address", FindingKind.IpAddress, RedactionMethod.Pseudonym, "IP")]
    [InlineData("builtin.mac-address", FindingKind.MacAddress, RedactionMethod.Pseudonym, "MAC")]
    [InlineData("builtin.secret", FindingKind.Secret, RedactionMethod.Label, "BÍ_MẬT")]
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

    [Fact]
    public void CreateBuiltInRule_EveryBuiltInKind_ReturnsEnabledRuleOfThatKind()
    {
        foreach (var kind in FindingKinds.BuiltInOrder)
        {
            var rule = DefaultProfile.CreateBuiltInRule(kind);

            Assert.Equal(kind, rule.Kind);
            Assert.True(rule.Enabled);
        }
    }

    [Fact]
    public void CreateBuiltInRule_Custom_ThrowsArgumentOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DefaultProfile.CreateBuiltInRule(FindingKind.Custom));
    }
}
