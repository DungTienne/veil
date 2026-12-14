using Veil.App.ViewModels;
using Veil.Core.Detection;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels;

public sealed class ErrorTextTests
{
    [Fact]
    public void ProfileErrorText_EveryCode_HasADistinctMessage()
    {
        ProfileErrorCode[] codes = Enum.GetValues<ProfileErrorCode>();

        string[] messages = [.. codes.Select(ProfileErrorText.For)];

        Assert.All(messages, message => Assert.False(string.IsNullOrWhiteSpace(message)));
        Assert.Equal(codes.Length, messages.Distinct().Count());
        Assert.Equal("Đã có bộ quy tắc khác dùng tên này.", ProfileErrorText.For(ProfileErrorCode.NameTaken));
    }

    [Fact]
    public void RuleErrorText_EveryErrorButNone_HasADistinctMessage()
    {
        CustomRuleError[] errors = [.. Enum.GetValues<CustomRuleError>().Where(error => error != CustomRuleError.None)];

        string[] messages = [.. errors.Select(RuleErrorText.For)];

        Assert.All(messages, message => Assert.False(string.IsNullOrWhiteSpace(message)));
        Assert.Equal(errors.Length, messages.Distinct().Count());
    }

    [Fact]
    public void ErrorText_UnknownValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ProfileErrorText.For((ProfileErrorCode)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => RuleErrorText.For(CustomRuleError.None));
    }
}
