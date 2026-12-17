using System.Text;
using Veil.Core.Detection;
using Veil.Core.Model;
using Xunit;

namespace Veil.Core.Tests.Detection;

/// <summary>Keys with a prefix, JWT, Bearer, private keys and URL passwords. The label-based values are in <see cref="SecretLabelDetectorTests"/>. All values are fake.</summary>
public sealed class SecretDetectorTests
{
    private const string SampleJwt =
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.SflKxwRJSMeKKF2QT4fwpMeJf36POk6yJV_adQssw5c";

    private readonly SecretDetector _detector = new(DetectionTestData.Rule(FindingKind.Secret));

    private Finding[] Detect(string text) => [.. _detector.Detect(DetectionTestData.Segment(text))];

    // A body that looks random but is not (cycles through letters, digits and capitals).
    private static string Body(int length, string alphabet = "aB3dE5gH7jK9mN1pQ2sT4vW6yZ8")
    {
        var builder = new StringBuilder(length);
        for (int i = 0; i < length; i++)
        {
            builder.Append(alphabet[i % alphabet.Length]);
        }

        return builder.ToString();
    }

    public static TheoryData<string> PrefixedKeys() =>
    [
        "AKIAIOSFODNN7EXAMPLE",
        "ASIAIOSFODNN7EXAMPLE",
        "ghp_" + Body(36, "aB3dE5gH7jK9mN1pQ2sT4vW6yZ8"),
        "gho_" + Body(36),
        "ghu_" + Body(40),
        "ghs_" + Body(36),
        "ghr_" + Body(36),
        "github_pat_" + Body(22, "aB3dE5gH7jK9_mN1pQ2sT4vW6yZ8"),
        "github_pat_11ABCDEFG0" + Body(40, "aB3dE5_gH7jK9"),
        "AIza" + Body(35, "aB3dE5gH7jK9_mN1-pQ2sT4vW6yZ8"),
        "xoxb-123456789012-" + Body(24),
        "xoxp-1234567890-abcdefABCDEF",
        "xoxa-1234567890",
        "xoxr-1234567890",
        "xoxs-1234567890",
        "sk-" + Body(48),
        "sk-ant-api03-" + Body(40, "aB3dE5gH7jK9_mN1-pQ2sT4vW6yZ8"),
        "sk-proj-" + Body(40, "aB3dE5gH7jK9_mN1-pQ2sT4vW6yZ8"),
        "sk_live_" + Body(24),
        "rk_live_" + Body(24),
        "sk_test_" + Body(24),
        "rk_test_" + Body(24),
    ];

    [Theory]
    [MemberData(nameof(PrefixedKeys))]
    public void Detect_PrefixedKey_ReturnsTheWholeKeyAsHigh(string key)
    {
        var finding = Assert.Single(Detect($"Key: {key}."));

        Assert.Equal(FindingKind.Secret, finding.Kind);
        Assert.Equal(key, finding.Value);
        Assert.Equal(5, finding.Start);
        Assert.Equal(key.Length, finding.Length);
        Assert.Equal(Confidence.High, finding.Confidence);
        Assert.Equal("builtin.Secret", finding.RuleId);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Theory]
    [InlineData("AKIAIOSFODNN7EXAMPL")] // 15 after the prefix
    [InlineData("AKIAIOSFODNN7EXAMPLES")] // 17 after the prefix
    [InlineData("akiaiosfodnn7example")] // Prefixes are case sensitive
    [InlineData("xAKIAIOSFODNN7EXAMPLE")]
    [InlineData("task-12345678901234567890")] // "sk-" inside a word
    [InlineData("sk-learn-pipeline-something-long")] // A hyphenated word without a digit or a capital
    [InlineData("sk-short1")]
    [InlineData("ghp_tooshort123")]
    [InlineData("xoxz-1234567890")]
    [InlineData("AIzaShort")]
    [InlineData("sk_live_short")]
    [InlineData("pk_live_" + "abcdefghijklmnop12")] // A publishable key is public
    public void Detect_LooksLikeAKeyButIsNot_ReturnsNothing(string text)
    {
        Assert.Empty(Detect($"Ghi chú {text} hết."));
    }

    [Theory]
    [InlineData("550e8400-e29b-41d4-a716-446655440000")] // UUID
    [InlineData("da39a3ee5e6b4b0d3255bfef95601890afd80709")] // SHA-1
    [InlineData("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")] // SHA-256
    [InlineData("d41d8cd98f00b204e9800998ecf8427e")] // MD5
    [InlineData("v1.2.3")]
    [InlineData("Phiên bản 10.0.19045.1234")]
    [InlineData("1.0.0-beta.1+build.5")]
    [InlineData("data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==")]
    [InlineData("Ngày 12/03/2024, số hợp đồng HD-2024-0001, tổng 1.234.567 đồng.")]
    public void Detect_HashesIdentifiersAndImageData_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
        Assert.Empty(Detect($"Mã: {text}"));
    }

    [Fact]
    public void Detect_Jwt_ReturnsTheWholeToken()
    {
        var finding = Assert.Single(Detect($"Phiên: {SampleJwt}."));

        Assert.Equal(SampleJwt, finding.Value);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Theory]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.e30")] // Two parts
    [InlineData("eyJabc.def.ghi")] // Parts too short
    [InlineData("xeyJhbGciOiJIUzI1NiIs.eyJzdWIiOiIxMjM0.SflKxwRJSMeKKF2")]
    public void Detect_NotAJwt_ReturnsNothing(string text)
    {
        Assert.Empty(Detect($"Ghi chú {text} hết."));
    }

    [Fact]
    public void Detect_BearerWithJwt_ReturnsOneFindingForTheTokenOnly()
    {
        string text = $"Authorization: Bearer {SampleJwt}";

        var finding = Assert.Single(Detect(text));

        Assert.Equal(SampleJwt, finding.Value);
        Assert.Equal(text.IndexOf("eyJ", StringComparison.Ordinal), finding.Start);
    }

    [Theory]
    [InlineData("Authorization: Bearer abcDEF1234567890xyz.", "abcDEF1234567890xyz")]
    [InlineData("authorization: bearer 1234567890abcdef", "1234567890abcdef")]
    [InlineData("curl -H \"Authorization: Bearer ya29.A0ARrdaM-abc_DEF123\"", "ya29.A0ARrdaM-abc_DEF123")]
    [InlineData("BEARER AbCdEfGhIjKlMnOpQr", "AbCdEfGhIjKlMnOpQr")]
    public void Detect_BearerToken_ReturnsTheTokenWithoutTheWord(string text, string token)
    {
        var finding = Assert.Single(Detect(text));

        Assert.Equal(token, finding.Value);
        Assert.Equal(text.IndexOf(token, StringComparison.Ordinal), finding.Start);
    }

    [Theory]
    [InlineData("Bearer abc123")] // Too short
    [InlineData("the bearer representatives signed")] // A long word is not a token
    [InlineData("Bearer <your_token_here_please>")]
    [InlineData("Bearer ****************")]
    [InlineData("Bearer xxxxxxxxxxxxxxxxxxxx")]
    public void Detect_BearerWithoutAToken_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_PrivateKeyBlock_ReturnsTheWholeBlockIncludingTheHeaderLines()
    {
        string block = "-----BEGIN RSA PRIVATE KEY-----\nMIIEowIBAAKCAQEAabcdefghijklmnopqrstuvwxyz0123456789ABCD\nzyxwvutsrqponmlkjihgfedcba9876543210ABCDEFGHIJKLMNOPQRST==\n-----END RSA PRIVATE KEY-----";
        string text = $"Khóa:\n{block}\nHết.";

        var finding = Assert.Single(Detect(text));

        Assert.Equal(block, finding.Value);
        Assert.Equal(text.IndexOf("-----BEGIN", StringComparison.Ordinal), finding.Start);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Theory]
    [InlineData("-----BEGIN PRIVATE KEY-----\nabc\n-----END PRIVATE KEY-----")]
    [InlineData("-----BEGIN ENCRYPTED PRIVATE KEY-----\r\nabc\r\n-----END ENCRYPTED PRIVATE KEY-----")]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----\nabc\n-----END OPENSSH PRIVATE KEY-----")]
    [InlineData("-----BEGIN EC PRIVATE KEY----------END EC PRIVATE KEY-----")]
    public void Detect_PrivateKeyBlockVariants_AreOneFinding(string block)
    {
        Assert.Equal(block, Assert.Single(Detect(block)).Value);
    }

    [Fact]
    public void Detect_TwoPrivateKeyBlocks_AreTwoFindings()
    {
        const string first = "-----BEGIN PRIVATE KEY-----\nabc\n-----END PRIVATE KEY-----";
        const string second = "-----BEGIN RSA PRIVATE KEY-----\ndef\n-----END RSA PRIVATE KEY-----";

        var findings = Detect($"{first}\n\n{second}");

        Assert.Equal([first, second], findings.Select(finding => finding.Value));
    }

    [Fact]
    public void Detect_BeginLineOnly_ReturnsTheHeaderLine()
    {
        var finding = Assert.Single(Detect("-----BEGIN RSA PRIVATE KEY-----"));

        Assert.Equal("-----BEGIN RSA PRIVATE KEY-----", finding.Value);
        Assert.Equal(0, finding.Start);
    }

    [Fact]
    public void Detect_BeginLineWithBase64LinesAndNoEnd_ReturnsHeaderAndTheBodyLines()
    {
        const string body = "-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASC\nKYwggSiAgEAAoIBAQC7VJTUt9Us8cKj";
        string text = $"{body}\nGhi chú: không phải khóa.";

        var finding = Assert.Single(Detect(text));

        Assert.Equal(body, finding.Value);
    }

    [Fact]
    public void Detect_EndLineOnly_ReturnsTheFooterLine()
    {
        var finding = Assert.Single(Detect("-----END PRIVATE KEY-----"));

        Assert.Equal("-----END PRIVATE KEY-----", finding.Value);
    }

    [Theory]
    [InlineData("MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7VJTUt9Us8cKj")] // A bare 64-char line of a split key (known limit)
    [InlineData("-----BEGIN CERTIFICATE-----")]
    [InlineData("-----BEGIN PUBLIC KEY-----")]
    [InlineData("-----------------------------")]
    public void Detect_NotAPrivateKeyHeader_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Theory]
    [InlineData("postgres://admin:p%40ss@db:5432/x", "p%40ss")]
    [InlineData("https://user:pa55w0rd@example.com/path", "pa55w0rd")]
    [InlineData("redis://:secret99@cache:6379", "secret99")]
    [InlineData("mongodb+srv://app:S3cr3t!x@cluster0.example.net/db", "S3cr3t!x")]
    [InlineData("ftp://backup:a:b:c@10.0.0.1", "a:b:c")]
    public void Detect_UrlWithPassword_ReturnsOnlyThePassword(string url, string password)
    {
        string text = $"Kết nối {url} xong.";

        var finding = Assert.Single(Detect(text));

        Assert.Equal(password, finding.Value);
        Assert.Equal(text.IndexOf(password, StringComparison.Ordinal), finding.Start);
        Assert.Equal(FindingEvidence.Format, finding.Evidence);
    }

    [Theory]
    [InlineData("ftp://anonymous@host")]
    [InlineData("https://example.com:8080/path")]
    [InlineData("https://host:80/a@b")]
    [InlineData("mailto:an@example.com")]
    [InlineData("postgres://user:<password>@host")]
    [InlineData("postgres://user:${DB_PASS}@host")]
    [InlineData("postgres://user:{password}@host")]
    [InlineData("postgres://user:*****@host")]
    [InlineData("see http://example.com/a?b=c")]
    public void Detect_UrlWithoutAPassword_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Detect_SeveralSecretsInOneText_AreReportedInTextOrder()
    {
        string text = $"A AKIAIOSFODNN7EXAMPLE, B {SampleJwt}, C postgres://u:p4ssw0rd@h/x";

        var findings = Detect(text);

        Assert.Equal(["AKIAIOSFODNN7EXAMPLE", SampleJwt, "p4ssw0rd"], findings.Select(finding => finding.Value));
        Assert.Equal(findings.OrderBy(finding => finding.Start), findings);
    }

    [Fact]
    public void Detect_ValueFoundByTwoWays_IsOneFindingWithBothPiecesOfEvidence()
    {
        var finding = Assert.Single(Detect($"token: {SampleJwt}"));

        Assert.Equal(SampleJwt, finding.Value);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ContextKeyword, finding.Evidence);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("Xin chào, đây là một đoạn văn bình thường không có gì nhạy cảm.")]
    public void Detect_PlainText_ReturnsNothing(string text)
    {
        Assert.Empty(Detect(text));
    }

    [Fact]
    public void Constructor_RuleOfAnotherKind_Throws()
    {
        Assert.Throws<ArgumentException>(() => new SecretDetector(DetectionTestData.Rule(FindingKind.Phone)));
        Assert.Throws<ArgumentNullException>(() => new SecretDetector(null!));
    }

    [Fact]
    public void Detect_NullSegment_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _detector.Detect(null!));
    }
}
