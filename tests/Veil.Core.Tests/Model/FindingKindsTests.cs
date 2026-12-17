using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Model;

public sealed class FindingKindsTests
{
    [Fact]
    public void BuiltInOrder_ListsEveryKindExceptCustomOnce()
    {
        var expected = Enum.GetValues<FindingKind>().Where(kind => kind != FindingKind.Custom).Order();

        Assert.Equal(expected, FindingKinds.BuiltInOrder.Order());
        Assert.Equal(FindingKinds.BuiltInOrder.Count, FindingKinds.BuiltInOrder.Distinct().Count());
    }

    [Fact]
    public void BuiltInOrder_StartsWithTheOriginalFourKinds()
    {
        Assert.Equal(
            [FindingKind.Phone, FindingKind.Email, FindingKind.CitizenId, FindingKind.LegacyId],
            FindingKinds.BuiltInOrder.Take(4));
    }

    [Theory]
    [InlineData(FindingKind.Phone, FindingCategory.Contact)]
    [InlineData(FindingKind.Email, FindingCategory.Contact)]
    [InlineData(FindingKind.CitizenId, FindingCategory.Identity)]
    [InlineData(FindingKind.LegacyId, FindingCategory.Identity)]
    [InlineData(FindingKind.TaxCode, FindingCategory.Identity)]
    [InlineData(FindingKind.Passport, FindingCategory.Identity)]
    [InlineData(FindingKind.SocialInsurance, FindingCategory.Identity)]
    [InlineData(FindingKind.HealthInsurance, FindingCategory.Identity)]
    [InlineData(FindingKind.DriverLicense, FindingCategory.Identity)]
    [InlineData(FindingKind.BankAccount, FindingCategory.Finance)]
    [InlineData(FindingKind.PaymentCard, FindingCategory.Finance)]
    [InlineData(FindingKind.DateOfBirth, FindingCategory.Other)]
    [InlineData(FindingKind.LicensePlate, FindingCategory.Other)]
    [InlineData(FindingKind.IpAddress, FindingCategory.Other)]
    [InlineData(FindingKind.MacAddress, FindingCategory.Other)]
    [InlineData(FindingKind.Secret, FindingCategory.Other)]
    [InlineData(FindingKind.Custom, FindingCategory.Custom)]
    public void CategoryOf_Kind_ReturnsItsCategory(FindingKind kind, FindingCategory expected)
    {
        Assert.Equal(expected, FindingKinds.CategoryOf(kind));
    }

    [Fact]
    public void CategoryOf_EveryBuiltInKind_IsNeverCustom()
    {
        Assert.All(FindingKinds.BuiltInOrder, kind => Assert.NotEqual(FindingCategory.Custom, FindingKinds.CategoryOf(kind)));
    }

    [Theory]
    [InlineData(FindingKind.Phone, true)]
    [InlineData(FindingKind.CitizenId, true)]
    [InlineData(FindingKind.LegacyId, true)]
    [InlineData(FindingKind.TaxCode, true)]
    [InlineData(FindingKind.SocialInsurance, true)]
    [InlineData(FindingKind.DriverLicense, true)]
    [InlineData(FindingKind.BankAccount, true)]
    [InlineData(FindingKind.PaymentCard, true)]
    [InlineData(FindingKind.Email, false)]
    [InlineData(FindingKind.Passport, false)]
    [InlineData(FindingKind.HealthInsurance, false)]
    [InlineData(FindingKind.DateOfBirth, false)]
    [InlineData(FindingKind.LicensePlate, false)]
    [InlineData(FindingKind.IpAddress, false)]
    [InlineData(FindingKind.MacAddress, false)]
    [InlineData(FindingKind.Secret, false)]
    [InlineData(FindingKind.Custom, false)]
    public void IsNumeric_Kind_ReturnsWhetherItIsComparedByDigits(FindingKind kind, bool expected)
    {
        Assert.Equal(expected, FindingKinds.IsNumeric(kind));
    }
}
