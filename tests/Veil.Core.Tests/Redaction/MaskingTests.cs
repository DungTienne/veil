using Veil.Core.Model;
using Veil.Core.Redaction;
using Xunit;

namespace Veil.Core.Tests.Redaction;

public sealed class MaskingTests
{
    [Theory]
    [InlineData("0912345678", "**********")]
    [InlineData("0912 345 678", "**** *** ***")]
    [InlineData("+84 912.345.678", "+** ***.***.***")]
    [InlineData("(024) 3999 8888", "(***) **** ****")]
    [InlineData("nguyen@gmail.com", "******@*****.***")]
    [InlineData("KH-1234", "**-****")]
    [InlineData("Nguyễn Văn A", "****** *** *")]
    [InlineData("", "")]
    [InlineData("---", "---")]
    public void MaskAll_Value_MasksLettersAndDigitsOnly(string value, string expected)
    {
        Assert.Equal(expected, Masking.MaskAll(value));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "0912345678", "091****678")]
    [InlineData(FindingKind.Phone, "0912 345 678", "091* *** 678")]
    [InlineData(FindingKind.Phone, "+84912345678", "+849*****678")]
    [InlineData(FindingKind.Phone, "024 3999 8888", "024 **** *888")]
    [InlineData(FindingKind.Phone, "1900 6868", "19** **68")] // 8 digits: only half may stay visible
    [InlineData(FindingKind.Phone, "912345678", "91*****78")] // 9 digits: only 4 kept
    [InlineData(FindingKind.Email, "nguyen@gmail.com", "n*****@gmail.com")]
    [InlineData(FindingKind.Email, "Nguyen.Van@Gmail.com", "N*****.***@Gmail.com")]
    [InlineData(FindingKind.Email, "abc@x.com", "a**@x.com")]
    [InlineData(FindingKind.Email, "ab@x.com", "**@x.com")]
    [InlineData(FindingKind.Email, "a@x.com", "*@x.com")]
    [InlineData(FindingKind.Email, "very.long.name@mail.example.org", "v***.****.****@mail.example.org")]
    [InlineData(FindingKind.Email, "a@b@c.com", "*@*@c.com")] // Split at the last @, the local part is "a@b"
    [InlineData(FindingKind.Email, "plainstring", "p*********g")] // No @: masked like a custom value
    [InlineData(FindingKind.Email, "@x.com", "@x.com")] // Nothing before the @
    [InlineData(FindingKind.CitizenId, "079095123789", "*********789")]
    [InlineData(FindingKind.LegacyId, "123456789", "******789")]
    [InlineData(FindingKind.LegacyId, "123 456 789", "*** *** 789")]
    [InlineData(FindingKind.Custom, "KH-123456", "K*-*****6")]
    [InlineData(FindingKind.Custom, "Nguyễn", "N****n")]
    [InlineData(FindingKind.Custom, "Nguyễn Văn An", "N***** *** *n")]
    [InlineData(FindingKind.Custom, "abc", "a**")] // 3 letters: at most 1 may stay
    [InlineData(FindingKind.Custom, "ab", "**")]
    [InlineData(FindingKind.Custom, "a", "*")]
    [InlineData(FindingKind.Custom, "", "")]
    [InlineData(FindingKind.Custom, "---", "---")]
    [InlineData(FindingKind.Phone, "12", "**")]
    [InlineData(FindingKind.CitizenId, "1", "*")]
    [InlineData(FindingKind.BankAccount, "0071000123456", "*********3456")]
    [InlineData(FindingKind.BankAccount, "123456", "***456")] // 6 digits: only half may stay
    [InlineData(FindingKind.PaymentCard, "4111 1111 1111 1111", "**** **** **** 1111")]
    [InlineData(FindingKind.PaymentCard, "378282246310005", "***********0005")]
    [InlineData(FindingKind.DateOfBirth, "05/03/1990", "**/**/1990")]
    [InlineData(FindingKind.DateOfBirth, "05.03.1990", "**.**.1990")]
    [InlineData(FindingKind.DateOfBirth, "1990-03-05", "1990-**-**")]
    [InlineData(FindingKind.DateOfBirth, "5/3/1990", "*/*/*990")] // 6 digits: only half may stay
    [InlineData(FindingKind.DateOfBirth, "ngày 05 tháng 3 năm 1990", "ngày ** tháng * năm 1990")]
    [InlineData(FindingKind.DateOfBirth, "1990", "****")] // A bare year has nothing else to hide
    [InlineData(FindingKind.DateOfBirth, "no digits", "** ***its")] // No year to keep: the last 3 stay like any other kind
    [InlineData(FindingKind.LicensePlate, "30A-123.45", "30*-***.**")]
    [InlineData(FindingKind.LicensePlate, "59X1-123.45", "59**-***.**")]
    [InlineData(FindingKind.LicensePlate, "29LD-12345", "29**-*****")]
    [InlineData(FindingKind.Secret, "AKIAIOSFODNN7EXAMPLE", "AKIA****************")]
    [InlineData(FindingKind.Secret, "ghp_abcdefghijklmnopqrstuvwxyz0123456789", "ghp_************************************")]
    [InlineData(FindingKind.Secret, "github_pat_11ABCDEFG0abcdefgh", "github_pat_******************")]
    [InlineData(FindingKind.Secret, "sk-ant-abc123def456ghi789", "sk-ant-******************")]
    [InlineData(FindingKind.Secret, "sk-abcdefghijklmnopqrstuvwxyz", "sk-**************************")]
    [InlineData(FindingKind.Secret, "sk-proj-abc123def456ghi789", "sk-proj-******************")]
    [InlineData(FindingKind.Secret, "sk_live_abcdefghijklmnop12", "sk_live_******************")]
    [InlineData(FindingKind.Secret, "sk_test_abcdefghijklmnop12", "sk_test_******************")]
    [InlineData(FindingKind.Secret, "rk_test_abcdefghijklmnop12", "rk_test_******************")]
    [InlineData(FindingKind.Secret, "xoxb-1234567890-abcdefghij", "xoxb-**********-**********")]
    [InlineData(FindingKind.Secret, "eyJhbGciOiJIUzI1NiJ9.e30.abc", "eyJ*****************.***.***")]
    [InlineData(FindingKind.Secret, "Bearer abcdefghijklmnop12", "Bearer ******************")]
    [InlineData(FindingKind.Secret, "hunter2secret", "*************")] // No known prefix: nothing stays
    [InlineData(FindingKind.Secret, "abc12", "*****")] // No known prefix: nothing stays, even for a short value
    [InlineData(FindingKind.TaxCode, "0101248141", "*******141")]
    [InlineData(FindingKind.TaxCode, "0101248141-001", "**********-001")]
    [InlineData(FindingKind.Passport, "B1234567", "*****567")]
    [InlineData(FindingKind.SocialInsurance, "7912345678", "*******678")]
    [InlineData(FindingKind.HealthInsurance, "DN4791234567890", "************890")]
    [InlineData(FindingKind.DriverLicense, "012345678901", "*********901")]
    [InlineData(FindingKind.IpAddress, "192.168.1.10", "***.***.1.10")]
    [InlineData(FindingKind.MacAddress, "AA:BB:CC:DD:EE:FF", "**:**:**:**:*E:FF")]
    public void MaskPartial_ByKind_KeepsTheAgreedCharacters(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, Masking.MaskPartial(kind, value));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "0912 345 678")]
    [InlineData(FindingKind.Email, "nguyen@gmail.com")]
    [InlineData(FindingKind.CitizenId, "079095123789")]
    [InlineData(FindingKind.Custom, "Khách hàng A-12")]
    [InlineData(FindingKind.BankAccount, "0071 0001 23456")]
    [InlineData(FindingKind.PaymentCard, "4111-1111-1111-1111")]
    [InlineData(FindingKind.DateOfBirth, "ngày 05 tháng 3 năm 1990")]
    [InlineData(FindingKind.DateOfBirth, "05/03/1990")]
    [InlineData(FindingKind.LicensePlate, "30A-123.45")]
    [InlineData(FindingKind.Secret, "Bearer abcdefghijklmnop12")]
    [InlineData(FindingKind.TaxCode, "0101248141-001")]
    [InlineData(FindingKind.IpAddress, "10.0.0.1/24")]
    [InlineData(FindingKind.MacAddress, "aa-bb-cc-dd-ee-ff")]
    public void MaskPartial_AnyValue_KeepsLengthAndSeparators(FindingKind kind, string value)
    {
        string masked = Masking.MaskPartial(kind, value);

        Assert.Equal(value.Length, masked.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsLetterOrDigit(value[i]))
            {
                Assert.Equal(value[i], masked[i]);
            }
        }
    }

    [Theory]
    [InlineData(FindingKind.BankAccount, "12345")]
    [InlineData(FindingKind.DateOfBirth, "1/1/1990")]
    [InlineData(FindingKind.LicensePlate, "30A-1234")]
    [InlineData(FindingKind.Secret, "abcdefg")]
    [InlineData(FindingKind.TaxCode, "123456")]
    [InlineData(FindingKind.Passport, "B123456")]
    public void MaskPartial_ShortValueOfNewKind_HidesAtLeastHalfOfTheCharacters(FindingKind kind, string value)
    {
        string masked = Masking.MaskPartial(kind, value);

        int hidden = masked.Count(ch => ch == '*');
        int total = value.Count(char.IsLetterOrDigit);
        Assert.True(hidden * 2 >= total, $"{hidden} of {total} hidden");
    }
}
