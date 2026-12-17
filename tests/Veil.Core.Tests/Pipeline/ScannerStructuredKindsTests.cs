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

    [Fact]
    public void Scan_PlainNumbersAndDates_AreNotReportedAsNewKinds()
    {
        Assert.Empty(Scan("Tổng 1.234.567.890 đồng, ngày 30/12/2024, phiên bản 10.0.19041.1, giờ 12:30:45, mục 1.2.3.4, đơn 20240101123456"));
    }
}
