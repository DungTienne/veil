using Veil.Core.Model;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Redaction;

public sealed class DefaultLabelsTests
{
    [Theory]
    [InlineData(FindingKind.Phone, "SĐT")]
    [InlineData(FindingKind.Email, "EMAIL")]
    [InlineData(FindingKind.CitizenId, "CCCD")]
    [InlineData(FindingKind.LegacyId, "CMND")]
    [InlineData(FindingKind.BankAccount, "STK")]
    [InlineData(FindingKind.PaymentCard, "THẺ")]
    [InlineData(FindingKind.TaxCode, "MST")]
    [InlineData(FindingKind.Passport, "HỘ_CHIẾU")]
    [InlineData(FindingKind.SocialInsurance, "BHXH")]
    [InlineData(FindingKind.HealthInsurance, "BHYT")]
    [InlineData(FindingKind.DriverLicense, "GPLX")]
    [InlineData(FindingKind.DateOfBirth, "NGÀY_SINH")]
    [InlineData(FindingKind.LicensePlate, "BIỂN_SỐ")]
    [InlineData(FindingKind.IpAddress, "IP")]
    [InlineData(FindingKind.MacAddress, "MAC")]
    [InlineData(FindingKind.Secret, "BÍ_MẬT")]
    [InlineData(FindingKind.Custom, "DỮ_LIỆU")]
    public void For_Kind_ReturnsItsLabel(FindingKind kind, string expected)
    {
        Assert.Equal(expected, DefaultLabels.For(kind));
    }

    [Fact]
    public void Resolve_BlankLabel_UsesTheDefaultOfTheKind()
    {
        Assert.Equal("STK", DefaultLabels.Resolve("  ", FindingKind.BankAccount));
        Assert.Equal("STK", DefaultLabels.Resolve(null, FindingKind.BankAccount));
        Assert.Equal("TK", DefaultLabels.Resolve(" TK ", FindingKind.BankAccount));
    }
}
