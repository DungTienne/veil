using System.Globalization;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Performance;

/// <summary>
/// Opt-in (<c>VEIL_PERF=1</c>, Release) measurement of the code matcher on a million fake text nodes, the size of a large
/// workbook (plan 24, batch 4 will call it for every text node of a file).
/// </summary>
[Collection(PerfSerial.Name)]
public sealed class RestorePerformanceTests
{
    private const int Nodes = 1_000_000;

    private const int CodesPerLabel = 20_000;

    private static readonly string[] _labels = ["SĐT", "EMAIL", "STK"];

    private static readonly string[] _plainTexts =
    [
        "Nguyễn Văn An",
        "Phòng kế toán, tầng 7",
        "Hà Nội, ngày 12 tháng 3 năm 2024",
        "Mã đơn hàng: DH-2024-001234",
        "Tổng cộng 1.250.000 đồng",
        "Ghi chú",
        "Số lượng 15, đơn giá 80000",
        "Công ty TNHH Minh Phát",
    ];

    [PerfFact]
    public void Restore_MillionTextNodes_OneInTwentyHasACode()
    {
        PseudonymLookup lookup = BuildLookup();
        var restorer = new TextRestorer(new TokenMatcher(lookup));
        string[] texts = BuildTexts();
        int restoredCount = 0;
        int pendingCount = 0;

        using var meter = PerfMeter.Start("restore 1,000,000 text nodes");
        foreach (string text in texts)
        {
            TextRestoreResult result = restorer.Restore(text, FuzzyAcceptance.All);
            restoredCount += result.Restored.Count;
            pendingCount += result.Pending.Count;
        }

        PerfResult measured = meter.Stop();
        PerfMeter.Report(measured.Describe(string.Create(CultureInfo.InvariantCulture, $"restored {restoredCount}, pending {pendingCount}")));

        Assert.Equal(Nodes / 20, restoredCount);
        Assert.Equal(0, pendingCount);
        Assert.True(measured.Elapsed < PerfLimits.RestoreNodes, $"The restore took {measured.Elapsed.TotalSeconds:F1} s (bound {PerfLimits.RestoreNodes.TotalSeconds:F0} s).");
    }

    private static PseudonymLookup BuildLookup()
    {
        var entries = new Dictionary<string, RecoveryEntry>(StringComparer.Ordinal);
        foreach (string label in _labels)
        {
            for (int number = 1; number <= CodesPerLabel; number++)
            {
                entries[$"[{label}_{number:D3}]"] = new RecoveryEntry("giá trị giả " + number.ToString(CultureInfo.InvariantCulture));
            }
        }

        return PseudonymLookup.From(new RecoveryKey(Guid.NewGuid(), DateTimeOffset.UtcNow, [], entries));
    }

    private static string[] BuildTexts()
    {
        var texts = new string[Nodes];
        for (int i = 0; i < Nodes; i++)
        {
            if (i % 20 != 0)
            {
                texts[i] = _plainTexts[i % _plainTexts.Length] + " " + (i % 977).ToString(CultureInfo.InvariantCulture);
                continue;
            }

            string label = _labels[i / 20 % _labels.Length];
            int number = (i / 20 % CodesPerLabel) + 1;
            string code = $"[{label}_{number:D3}]";
            texts[i] = (i / 20 % 3) switch
            {
                0 => $"Liên hệ {code} để biết thêm",
                1 => $"Liên hệ {label.ToLowerInvariant()} {number} để biết thêm",
                _ => code,
            };
        }

        return texts;
    }
}
