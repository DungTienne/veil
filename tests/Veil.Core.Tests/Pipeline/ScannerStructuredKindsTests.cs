using Veil.Core.Model;
using Veil.Core.Pipeline;
using Xunit;

namespace Veil.Core.Tests.Pipeline;

/// <summary>The structured data kinds (cards, tax codes, passports, ...) scanned with the default profile.</summary>
public sealed class ScannerStructuredKindsTests
{
    private readonly Scanner _scanner = new(PipelineTestData.Default());

    private IReadOnlyList<Finding> Scan(string text, string? context = null) =>
        _scanner.Scan(new TextSegment(new TextLocation("text", 0), text, context)).Findings;

    [Fact]
    public void Scan_LineWithSeveralNewKinds_ReportsEachOnceInTextOrder()
    {
        const string text =
            "Thẻ 4111 1111 1111 1111, MAC 00:1A:2B:3C:4D:5E, IP 192.168.1.1, xe 30A-123.45, hộ chiếu B1234567, BHYT DN4012345678901, MST 0101248141-001.";

        var findings = Scan(text);

        Assert.Collection(
            findings,
            card => Assert.Equal((FindingKind.PaymentCard, "4111 1111 1111 1111"), (card.Kind, card.Value)),
            mac => Assert.Equal((FindingKind.MacAddress, "00:1A:2B:3C:4D:5E"), (mac.Kind, mac.Value)),
            ip => Assert.Equal((FindingKind.IpAddress, "192.168.1.1"), (ip.Kind, ip.Value)),
            plate => Assert.Equal((FindingKind.LicensePlate, "30A-123.45"), (plate.Kind, plate.Value)),
            passport => Assert.Equal((FindingKind.Passport, "B1234567"), (passport.Kind, passport.Value)),
            insurance => Assert.Equal((FindingKind.HealthInsurance, "DN4012345678901"), (insurance.Kind, insurance.Value)),
            tax => Assert.Equal((FindingKind.TaxCode, "0101248141-001"), (tax.Kind, tax.Value)));
        Assert.Equal(findings.OrderBy(finding => finding.Start), findings);
    }

    [Theory]
    [InlineData("Vietcombank, thẻ 5555 5555 5555 4444", "5555 5555 5555 4444")]
    [InlineData("STK 4111111111111111", "4111111111111111")]
    public void Scan_ValidCardNumberWithBankKeyword_IsACardNotABankAccount(string text, string number)
    {
        var finding = Assert.Single(Scan(text));

        Assert.Equal((FindingKind.PaymentCard, number), (finding.Kind, finding.Value));
    }

    [Fact]
    public void Scan_AccountNumberAfterBankKeyword_StaysABankAccount()
    {
        var finding = Assert.Single(Scan("Vietcombank, STK 0011004123456"));

        Assert.Equal((FindingKind.BankAccount, "0011004123456"), (finding.Kind, finding.Value));
    }
    [Fact]
    public void Scan_TwelveDigitsAfterTaxKeyword_IsATaxCodeNotACitizenId()
    {
        var finding = Assert.Single(Scan("MST: 079201234567"));

        Assert.Equal((FindingKind.TaxCode, "079201234567"), (finding.Kind, finding.Value));
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Fact]
    public void Scan_TwelveDigitsAfterCitizenIdKeyword_StaysACitizenId()
    {
        var finding = Assert.Single(Scan("CCCD: 079201234567"));

        Assert.Equal(FindingKind.CitizenId, finding.Kind);
    }

    [Fact]
    public void Scan_TwelveDigitsWithoutKeyword_StaysACitizenId()
    {
        var finding = Assert.Single(Scan("079201234567"));

        Assert.Equal(FindingKind.CitizenId, finding.Kind);
    }

    [Fact]
    public void Scan_TwelveDigitsInTaxColumn_IsATaxCode()
    {
        var finding = Assert.Single(Scan("079201234567", context: "Mã số thuế"));

        Assert.Equal(FindingKind.TaxCode, finding.Kind);
    }

    [Fact]
    public void Scan_TenDigitsAfterTaxKeyword_IsATaxCodeNotAPhone()
    {
        var finding = Assert.Single(Scan("MST: 0912345678"));

        Assert.Equal(FindingKind.TaxCode, finding.Kind);
    }

    [Fact]
    public void Scan_TenDigitsAfterPhoneKeyword_StaysAPhone()
    {
        var finding = Assert.Single(Scan("SĐT: 0912345678"));

        Assert.Equal(FindingKind.Phone, finding.Kind);
    }

    [Fact]
    public void Scan_TenDigitsAfterHealthInsuranceKeyword_IsHealthInsuranceNotAPhone()
    {
        var finding = Assert.Single(Scan("BHYT: 0912345678"));

        Assert.Equal(FindingKind.HealthInsurance, finding.Kind);
    }

    [Theory]
    [InlineData("STK: 0912345678", FindingKind.BankAccount)]
    [InlineData("Số tài khoản 079201234567", FindingKind.BankAccount)]
    [InlineData("Vietcombank 0011004123456", FindingKind.BankAccount)]
    [InlineData("SĐT 0912345678", FindingKind.Phone)]
    [InlineData("BHXH: 0912345678", FindingKind.SocialInsurance)]
    [InlineData("GPLX: 079201234567", FindingKind.DriverLicense)]
    [InlineData("CCCD: 079201234567", FindingKind.CitizenId)]
    [InlineData("Bằng lái: 0912345678", FindingKind.DriverLicense)]
    public void Scan_DigitsThatSeveralKindsCouldOwn_GoToTheKindWhoseKeywordIsNearby(string text, FindingKind expected)
    {
        var finding = Assert.Single(Scan(text));

        Assert.Equal(expected, finding.Kind);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Theory]
    [InlineData("0912345678", "Số tài khoản", FindingKind.BankAccount)]
    [InlineData("0912345678", "Mã BHXH", FindingKind.SocialInsurance)]
    [InlineData("079201234567", "Số GPLX", FindingKind.DriverLicense)]
    [InlineData("05/03/1990", "Ngày sinh", FindingKind.DateOfBirth)]
    public void Scan_KeywordInColumnHeader_ReportsTheKind(string text, string header, FindingKind expected)
    {
        var finding = Assert.Single(Scan(text, context: header));

        Assert.Equal(expected, finding.Kind);
        Assert.Equal(FindingEvidence.Format | FindingEvidence.ColumnHeader, finding.Evidence & (FindingEvidence.Format | FindingEvidence.ColumnHeader));
    }

    [Theory]
    [InlineData("Ngày sinh: 05/03/1990")]
    [InlineData("DOB 1990-03-05")]
    [InlineData("Sinh ngày 05 tháng 3 năm 1990")]
    [InlineData("Năm sinh: 1990")]
    public void Scan_DateOfBirthWithKeyword_IsReported(string text)
    {
        var finding = Assert.Single(Scan(text));

        Assert.Equal(FindingKind.DateOfBirth, finding.Kind);
        Assert.Equal(Confidence.High, finding.Confidence);
    }

    [Theory]
    [InlineData("Ngày ký: 05/03/2024")]
    [InlineData("Ngày 05 tháng 3 năm 1990")]
    [InlineData("Tổng 1.234.567 đồng")]
    [InlineData("tổng tiền 1.234.567.890 đồng")]
    [InlineData("Mã số 0912345679123")]
    [InlineData("Năm 1990")]
    public void Scan_KeywordRequiredKindsWithoutKeyword_AreNotReported(string text)
    {
        Assert.DoesNotContain(Scan(text), finding => finding.Kind is FindingKind.BankAccount or FindingKind.SocialInsurance or FindingKind.DriverLicense or FindingKind.DateOfBirth);
    }

    [Fact]
    public void Scan_PlainNumbersAndDates_AreNotReportedAsNewKinds()
    {
        Assert.Empty(Scan("Tổng 1.234.567.890 đồng, ngày 30/12/2024, phiên bản 10.0.19041.1, giờ 12:30:45, mục 1.2.3.4, đơn 20240101123456"));
    }
}
