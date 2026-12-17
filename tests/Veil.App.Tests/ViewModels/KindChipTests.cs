using Veil.App.Resources;
using Veil.App.ViewModels;
using Veil.Core.Model;
using Xunit;

namespace Veil.App.Tests.ViewModels;

public sealed class KindChipTests
{
    public static TheoryData<FindingKind> Kinds => [.. Enum.GetValues<FindingKind>()];

    [Theory]
    [InlineData(FindingKind.Phone, true, false, false, false, false, false)]
    [InlineData(FindingKind.Email, false, true, false, false, false, false)]
    [InlineData(FindingKind.CitizenId, false, false, true, false, false, false)]
    [InlineData(FindingKind.LegacyId, false, false, true, false, false, false)]
    [InlineData(FindingKind.Passport, false, false, true, false, false, false)]
    [InlineData(FindingKind.DriverLicense, false, false, true, false, false, false)]
    [InlineData(FindingKind.TaxCode, false, false, true, false, false, false)]
    [InlineData(FindingKind.SocialInsurance, false, false, true, false, false, false)]
    [InlineData(FindingKind.HealthInsurance, false, false, true, false, false, false)]
    [InlineData(FindingKind.BankAccount, false, false, false, true, false, false)]
    [InlineData(FindingKind.PaymentCard, false, false, false, true, false, false)]
    [InlineData(FindingKind.DateOfBirth, false, false, false, false, true, false)]
    [InlineData(FindingKind.LicensePlate, false, false, false, false, true, false)]
    [InlineData(FindingKind.IpAddress, false, false, false, false, true, false)]
    [InlineData(FindingKind.MacAddress, false, false, false, false, true, false)]
    [InlineData(FindingKind.Secret, false, false, false, false, true, false)]
    [InlineData(FindingKind.Custom, false, false, false, false, false, true)]
    public void Flags_FollowTheCategoryOfTheKind(FindingKind kind, bool phone, bool email, bool id, bool finance, bool other, bool custom)
    {
        var chip = new KindChip(kind, "x");

        Assert.Equal((phone, email, id, finance, other, custom), (chip.IsPhone, chip.IsEmail, chip.IsId, chip.IsFinance, chip.IsOther, chip.IsCustom));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Flags_ExactlyOneColorIsChosenForEveryKind(FindingKind kind)
    {
        var chip = new KindChip(kind, "x");

        bool[] flags = [chip.IsPhone, chip.IsEmail, chip.IsId, chip.IsFinance, chip.IsOther, chip.IsCustom];
        Assert.Equal(1, flags.Count(flag => flag));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "phone")]
    [InlineData(FindingKind.Email, "mail")]
    [InlineData(FindingKind.CitizenId, "contact_card")]
    [InlineData(FindingKind.LegacyId, "contact_card")]
    [InlineData(FindingKind.Passport, "book_globe")]
    [InlineData(FindingKind.DriverLicense, "person_board")]
    [InlineData(FindingKind.TaxCode, "receipt")]
    [InlineData(FindingKind.SocialInsurance, "shield_person")]
    [InlineData(FindingKind.HealthInsurance, "heart_pulse")]
    [InlineData(FindingKind.BankAccount, "building_bank")]
    [InlineData(FindingKind.PaymentCard, "payment")]
    [InlineData(FindingKind.DateOfBirth, "calendar")]
    [InlineData(FindingKind.LicensePlate, "vehicle_car")]
    [InlineData(FindingKind.IpAddress, "globe")]
    [InlineData(FindingKind.MacAddress, "router")]
    [InlineData(FindingKind.Secret, "key")]
    [InlineData(FindingKind.Custom, "tag")]
    public void IconName_IsOneIconPerKind(FindingKind kind, string expected) => Assert.Equal(expected, new KindChip(kind, "x").IconName);

    [Fact]
    public void ForCategory_ColorsByTheCategoryAndUsesTheCategoryIcon()
    {
        KindChip finance = KindChip.ForCategory(FindingCategory.Finance, "Tài chính (2)");
        KindChip contact = KindChip.ForCategory(FindingCategory.Contact, "Liên hệ (2)");

        Assert.True(finance.IsFinance);
        Assert.Equal("building_bank", finance.IconName);
        Assert.Equal("Tài chính (2)", finance.Text);
        Assert.Equal("person", contact.IconName);
        Assert.Equal(FindingCategory.Contact, contact.Category);
    }

    [Theory]
    [InlineData(FindingKind.Phone, FindingKind.Phone)]
    [InlineData(FindingKind.Email, FindingKind.Email)]
    [InlineData(FindingKind.Custom, FindingKind.Custom)]
    [InlineData(FindingKind.LegacyId, FindingKind.CitizenId)]
    [InlineData(FindingKind.Passport, FindingKind.CitizenId)]
    [InlineData(FindingKind.BankAccount, FindingKind.PaymentCard)]
    [InlineData(FindingKind.Secret, FindingKind.Secret)]
    [InlineData(FindingKind.MacAddress, FindingKind.Secret)]
    public void BucketOf_PhoneEmailAndCustomStandAlone_TheOthersShareTheLineOfTheirCategory(FindingKind kind, FindingKind expected) =>
        Assert.Equal(expected, KindChip.BucketOf(kind));

    [Theory]
    [MemberData(nameof(Kinds))]
    public void KindName_EveryKind_HasAName(FindingKind kind) =>
        Assert.False(string.IsNullOrWhiteSpace(ProfileSummaryFormatter.KindName(kind)));

    [Fact]
    public void CategoryName_NamesTheFourBuiltInCategories()
    {
        Assert.Equal(
            ["Liên hệ", "Giấy tờ", "Tài chính", "Khác"],
            new[] { FindingCategory.Contact, FindingCategory.Identity, FindingCategory.Finance, FindingCategory.Other }
                .Select(ProfileSummaryFormatter.CategoryName));
        Assert.Equal(Strings.Kind_Custom_Name, ProfileSummaryFormatter.CategoryName(FindingCategory.Custom));
    }
}
