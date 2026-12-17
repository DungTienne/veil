using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>Secrets (keys, tokens, passwords, private keys) scanned together with the other kinds of the default profile.</summary>
public sealed class ScannerSecretTests
{
    private readonly Scanner _scanner = new(PipelineTestData.Default());

    private IReadOnlyList<Finding> Scan(string text, Scanner? scanner = null) =>
        (scanner ?? _scanner).Scan(new TextSegment(new TextLocation("text", 0), text)).Findings;

    [Fact]
    public void Scan_SecretsAmongOtherKinds_ReportsEachInTextOrder()
    {
        const string text = "SĐT 0912345678, mật khẩu: Abc@12345, email an@example.com, khóa AKIAIOSFODNN7EXAMPLE.";

        var findings = Scan(text);

        Assert.Collection(
            findings,
            phone => Assert.Equal((FindingKind.Phone, "0912345678"), (phone.Kind, phone.Value)),
            password => Assert.Equal((FindingKind.Secret, "Abc@12345"), (password.Kind, password.Value)),
            email => Assert.Equal((FindingKind.Email, "an@example.com"), (email.Kind, email.Value)),
            key => Assert.Equal((FindingKind.Secret, "AKIAIOSFODNN7EXAMPLE"), (key.Kind, key.Value)));
    }

    [Theory]
    [InlineData("Mật khẩu: 0912345678")]
    [InlineData("OTP: 0912345678")]
    public void Scan_PasswordThatIsAlsoAPhoneNumber_IsASecretBecauseTheLabelWins(string text)
    {
        var finding = Assert.Single(Scan(text));

        Assert.Equal(FindingKind.Secret, finding.Kind);
        Assert.Equal("0912345678", finding.Value);
    }

    [Fact]
    public void Scan_MultiLineText_FindsPasswordsKeysAndPrivateKeyBlock()
    {
        const string block = "-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASC\n-----END PRIVATE KEY-----";
        string text = $"Thông tin truy cập:\nUser: admin\nMật khẩu: Abc@12345\nOTP: 123456\n{block}\nHết.";

        var findings = Scan(text);

        Assert.Equal(["Abc@12345", "123456", block], findings.Select(finding => finding.Value));
        Assert.All(findings, finding => Assert.Equal(FindingKind.Secret, finding.Kind));
        Assert.All(findings, finding => Assert.Equal(finding.Value, text.Substring(finding.Start, finding.Length)));
    }

    [Fact]
    public void Scan_SecretOnTheAllowlist_IsSkippedExactly()
    {
        Scanner scanner = new(PipelineTestData.Default(new AllowlistEntry("Abc@12345", "Sample")));

        var findings = Scan("Mật khẩu: Abc@12345, MK: abc@12345", scanner);

        Assert.Equal("abc@12345", Assert.Single(findings).Value);
    }

    [Fact]
    public void Scan_SecretRuleDisabled_FindsNoSecret()
    {
        var profile = PipelineTestData.Default();
        Scanner scanner = new(profile with
        {
            Rules = [.. profile.Rules.Select(rule => rule is BuiltInRule { Kind: FindingKind.Secret } ? rule with { Enabled = false } : rule)],
        });

        Assert.Empty(Scan("Mật khẩu: Abc@12345 AKIAIOSFODNN7EXAMPLE", scanner));
    }
}
