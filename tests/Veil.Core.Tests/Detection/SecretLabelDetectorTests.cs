using System.Text;
using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

/// <summary>The value after a label ("mật khẩu", "password", "OTP", "api key", ...) found by <see cref="SecretDetector"/>. All values are fake.</summary>
public sealed class SecretLabelDetectorTests
{
    private readonly SecretDetector _detector = new(DetectionTestData.Rule(FindingKind.Secret));

    private Finding[] Detect(string text) => [.. _detector.Detect(DetectionTestData.Segment(text))];

    [Theory]
    [InlineData("MK: Abc@12345", "Abc@12345")]
    [InlineData("Mật khẩu: Abc@12345", "Abc@12345")]
    [InlineData("MẬT KHẨU: Abc@12345", "Abc@12345")]
    [InlineData("Mat khau: Abc@12345", "Abc@12345")]
    [InlineData("mật  khẩu = hunter2x", "hunter2x")]
    [InlineData("Password: hunter2x", "hunter2x")]
    [InlineData("passwd=hunter2x", "hunter2x")]
    [InlineData("Pwd: hunter2x", "hunter2x")]
    [InlineData("DB_PASSWORD=hunter2x", "hunter2x")]
    [InlineData("Pass: hunter2x", "hunter2x")]
    [InlineData("OTP: 123456", "123456")]
    [InlineData("Mã OTP: 123456", "123456")]
    [InlineData("mã pin: 4821", "4821")]
    [InlineData("PIN = 48210000", "48210000")]
    [InlineData("API key: abcd1234efgh", "abcd1234efgh")]
    [InlineData("api_key=abcd1234efgh", "abcd1234efgh")]
    [InlineData("apikey: abcd1234efgh", "abcd1234efgh")]
    [InlineData("Secret: abcd1234efgh", "abcd1234efgh")]
    [InlineData("Secret key = abcd1234efgh", "abcd1234efgh")]
    [InlineData("Client secret: abcd1234efgh", "abcd1234efgh")]
    [InlineData("client_secret=abcd1234efgh", "abcd1234efgh")]
    [InlineData("Token: abcd1234efgh", "abcd1234efgh")]
    [InlineData("access_token=abcd1234efgh", "abcd1234efgh")]
    [InlineData("Access token: abcd1234efgh", "abcd1234efgh")]
    public void Detect_ValueAfterLabelAndSeparator_ReturnsOnlyTheValue(string text, string value)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(FindingKind.Secret, finding.Kind);
        Assert.Equal(value, finding.Value);
        Assert.Equal(text.IndexOf(value, StringComparison.Ordinal), finding.Start);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal(FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("Mật khẩu – Abc@12345", "Abc@12345")]
    [InlineData("MK - Abc@12345", "Abc@12345")]
    [InlineData("MK    :   Abc@12345", "Abc@12345")]
    [InlineData("Mật khẩu\u00A0Abc@12345", "Abc@12345")]
    [InlineData("MK 123456", "123456")]
    [InlineData("OTP 123456", "123456")]
    [InlineData("Mã OTP 123456", "123456")]
    [InlineData("mã pin 4821", "4821")]
    [InlineData("Password Abc12345", "Abc12345")]
    [InlineData("pwd hunter2x", "hunter2x")]
    [InlineData("mk aBcdefgh", "aBcdefgh")]
    public void Detect_ValueAfterSpacesOrDash_NeedsALabelThatAllowsIt(string text, string value)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(value, finding.Value);
    }

    [Theory]
    [InlineData("Pass hunter2x")]
    [InlineData("Token abcd1234efgh")]
    [InlineData("Secret abcd1234efgh")]
    [InlineData("Pin 48210000")]
    [InlineData("API key abcd1234efgh")]
    [InlineData("Pass - hunter2x")]
    [InlineData("Token - abcd1234efgh")]
    public void Detect_GenericLabelWithoutColonOrEquals_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("Password=Secr3t!;Server=x", "Secr3t!")]
    [InlineData("Server=db;User Id=sa;Password=Secr3t!;Database=x", "Secr3t!")]
    [InlineData("Server=db;User Password=Secr3t!;", "Secr3t!")]
    [InlineData("Data Source=db;Pwd=Abc12345;Encrypt=true", "Abc12345")]
    [InlineData("Server=db; Password = Abc12345 ; x=1", "Abc12345")]
    [InlineData("Password=\"Abc;12345\";Server=x", "Abc;12345")]
    public void Detect_ConnectionString_ReturnsThePasswordUpToTheSemicolon(string text, string value)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(value, finding.Value);
        Assert.Equal(text.IndexOf(value, StringComparison.Ordinal), finding.Start);
    }

    [Theory]
    [InlineData("Mật khẩu: \"mật khẩu của tôi 123\"", "mật khẩu của tôi 123")]
    [InlineData("password: 'two words 12'", "two words 12")]
    [InlineData("Mật khẩu: “Abc 12345”", "Abc 12345")]
    [InlineData("{\"password\": \"abc12345\"}", "abc12345")]
    [InlineData("{\"token\":\"abc123def\"}", "abc123def")]
    [InlineData("'api_key': 'abcd1234efgh'", "abcd1234efgh")]
    public void Detect_QuotedValue_ReturnsWhatIsInsideTheQuotes(string text, string value)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(value, finding.Value);
        Assert.Equal(text.IndexOf(value, StringComparison.Ordinal), finding.Start);
    }

    [Theory]
    [InlineData("Mật khẩu: Abc@12345.", "Abc@12345")]
    [InlineData("(mật khẩu: Abc@12345)", "Abc@12345")]
    [InlineData("Mật khẩu: Abc@12345, vui lòng đổi.", "Abc@12345")]
    [InlineData("Mật khẩu: Abc@12345; đổi sau", "Abc@12345")]
    [InlineData("Mật khẩu: Abc(1)2345", "Abc(1)2345")]
    [InlineData("password=abc12345\"", "abc12345")]
    [InlineData("MK: Secr3t!", "Secr3t!")]
    public void Detect_ValueEnd_StopsAtWhiteSpaceSemicolonOrComma(string text, string value)
    {
        Assert.Equal(value, Assert.Single(Detect(text)).Value);
    }

    [Fact]
    public void Detect_PasswordWithSpacesUnquoted_ReturnsOnlyTheFirstWord()
    {
        // Known limit: a password with spaces is only found whole when it is quoted.
        Assert.Equal("Abc@123", Assert.Single(Detect("Mật khẩu: Abc@123 456 xyz")).Value);
    }

    [Fact]
    public void Detect_AccountAndPasswordOnOneLine_ReportsOnlyThePassword()
    {
        var finding = Assert.Single(Detect("Tài khoản: admin / Mật khẩu: Abc@12345"));

        Assert.Equal("Abc@12345", finding.Value);
    }

    [Fact]
    public void Detect_SeveralLabels_ReportEachValue()
    {
        var findings = Detect("MK: Abc@12345 OTP: 654321, token=abcd1234efgh");

        Assert.Equal(["Abc@12345", "654321", "abcd1234efgh"], findings.Select(finding => finding.Value));
    }

    [Fact]
    public void Detect_LabelsOnSeparateLines_ReportEachValueAndDoNotRunOverTheLineBreak()
    {
        var findings = Detect("Mật khẩu:\nAbc@12345\nOTP: 123456\nPassword: hunter2x");

        Assert.Equal(["123456", "hunter2x"], findings.Select(finding => finding.Value));
    }

    [Fact]
    public void Detect_LabelInsideTheValueOfTheLabelBefore_IsPartOfThatValue()
    {
        var finding = Assert.Single(Detect("Password: pass:word123"));

        Assert.Equal("pass:word123", finding.Value);
    }

    [Fact]
    public void Detect_TokenLabelBeforeBearer_ReportsTheBearerTokenOnce()
    {
        var finding = Assert.Single(Detect("token: Bearer abcDEF1234567890xyz"));

        Assert.Equal("abcDEF1234567890xyz", finding.Value);
    }

    [Theory]
    [InlineData("Password: ***")]
    [InlineData("Password: ********")]
    [InlineData("Password: xxxx")]
    [InlineData("Password: XXXXXX")]
    [InlineData("Password: ....")]
    [InlineData("Password: ••••••")]
    [InlineData("Password: <your password>")]
    [InlineData("Password: <password>")]
    [InlineData("Password: {password}")]
    [InlineData("Password: ${DB_PASSWORD}")]
    [InlineData("Password: [hidden]")]
    [InlineData("Password: (trống)")]
    [InlineData("Password: none")]
    [InlineData("Password: N/A")]
    [InlineData("Password: required")]
    [InlineData("Mật khẩu: không có")]
    [InlineData("Mật khẩu: trống")]
    [InlineData("Mật khẩu: chưa có")]
    [InlineData("Mật khẩu: \"không có\"")]
    [InlineData("Pass: chưa có")]
    [InlineData("Token: ")]
    [InlineData("Password:")]
    [InlineData("Password=;Server=x")]
    [InlineData("Password: \"\"")]
    [InlineData("OTP: 12")] // Too short
    [InlineData("Mật khẩu: abc")]
    public void Detect_PlaceholderOrEmptyValue_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("passport: B1234567")]
    [InlineData("Passenger: 123456")]
    [InlineData("passenger: Abc12345")]
    [InlineData("mkt: abc1234")]
    [InlineData("Token ring network: 4 Mbps")]
    [InlineData("token ring: 16 Mbps")]
    [InlineData("Passwords: abc12345")]
    [InlineData("password-protected: abc12345")]
    [InlineData("Compass = 12345")]
    [InlineData("Tokens: abc12345")]
    [InlineData("Pinned: abc12345")]
    [InlineData("Spin = 123456")]
    [InlineData("Apikeys: abc12345")]
    [InlineData("Secretary: Nguyễn Văn An")]
    public void Detect_WordThatOnlyContainsALabel_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("mật khẩu phải có 8 ký tự")]
    [InlineData("Mật khẩu mới")]
    [InlineData("Mật khẩu của bạn đã được đổi")]
    [InlineData("Quên mật khẩu? Bấm vào đây")]
    [InlineData("mk đã gửi qua email")]
    [InlineData("password must be 8 characters")]
    [InlineData("Password policy 2024 applies")]
    [InlineData("Password 8")]
    [InlineData("Password Reset")]
    [InlineData("Password Manager")]
    [InlineData("mk abcdefgh")]
    [InlineData("mk Abcdefgh")]
    [InlineData("OTP hết hạn sau 5 phút")]
    [InlineData("Mã OTP của bạn là 123456")]
    [InlineData("Mật khẩu: tạm thời")]
    [InlineData("Mật khẩu: ngẫu nhiên")]
    [InlineData("Mật khẩu: không đổi")]
    public void Detect_ProseAfterALabel_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_TextWithDiacriticsNotComposed_MapsTheValueBackToTheStoredText()
    {
        // "Mật khẩu: Mậtkhẩu1" stored as letters plus loose diacritics.
        string text = "Ghi chú — Mật khẩu: Mậtkhẩu1 hết.".Normalize(NormalizationForm.FormD);
        string value = "Mậtkhẩu1".Normalize(NormalizationForm.FormD);

        var finding = Assert.Single(Detect(text));

        Assert.Equal(value, finding.Value);
        Assert.Equal(text.IndexOf(value, StringComparison.Ordinal), finding.Start);
    }

    [Fact]
    public void Detect_LabelWithoutPrecomposedAnchorsInAnAsciiFreeText_StillFindsTheValue()
    {
        // Decomposed "khẩu" contains no precomposed anchor; the loose diacritics alone send the text to the label path.
        string text = "Mật khẩu: Abc@12345".Normalize(NormalizationForm.FormD);

        Assert.Equal("Abc@12345", Assert.Single(Detect(text)).Value);
    }

    [Fact]
    public void Detect_LoneSurrogateInText_DoesNotThrow()
    {
        Assert.Equal("Abc@12345", Assert.Single(Detect("\uD800 mật khẩu: Abc@12345")).Value);
    }

    [Theory]
    [InlineData("data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==")]
    [InlineData("Hash: da39a3ee5e6b4b0d3255bfef95601890afd80709")]
    [InlineData("ID: 550e8400-e29b-41d4-a716-446655440000")]
    [InlineData("Version: 10.0.19045.1234")]
    public void Detect_ValuesThatLookLikeSecretsButAreNotLabelled_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("Hash: 0123456789abcdef")]
    [InlineData("Version: 10.0.19045.1234")]
    public void Detect_UnrelatedLabelBeforeAHash_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_LabelledBase64_IsReported()
    {
        const string image = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mN";

        Assert.Equal(image, Assert.Single(Detect($"token: {image}")).Value);
    }
}
