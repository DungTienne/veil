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
    public void MaskPartial_ByKind_KeepsTheAgreedCharacters(FindingKind kind, string value, string expected)
    {
        Assert.Equal(expected, Masking.MaskPartial(kind, value));
    }

    [Theory]
    [InlineData(FindingKind.Phone, "0912 345 678")]
    [InlineData(FindingKind.Email, "nguyen@gmail.com")]
    [InlineData(FindingKind.CitizenId, "079095123789")]
    [InlineData(FindingKind.Custom, "Khách hàng A-12")]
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
}
