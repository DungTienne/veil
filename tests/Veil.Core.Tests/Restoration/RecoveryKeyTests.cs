using Veil.Core.Model;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.Core.Tests.Restoration;

public sealed class RecoveryKeyTests
{
    [Fact]
    public void ToString_Key_RevealsNeitherValuesNorFileNames()
    {
        RecoveryKey key = RecoveryTestData.Key();

        string text = key.ToString();

        Assert.DoesNotContain("0912", text, StringComparison.Ordinal);
        Assert.DoesNotContain("nguyen.van.a", text, StringComparison.Ordinal);
        Assert.DoesNotContain("khach-hang", text, StringComparison.Ordinal);
        Assert.DoesNotContain("1234567890123", text, StringComparison.Ordinal);
        Assert.Contains("Codes = 4", text, StringComparison.Ordinal);
        Assert.Contains(key.Id.ToString(), text, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_Entry_RevealsNeitherTheOriginalNorTheRawValue()
    {
        var entry = new RecoveryEntry("0912 345 678", new OriginalCell(OriginalCellKind.Number, "912345678"));

        string text = entry.ToString();

        Assert.DoesNotContain("0912", text, StringComparison.Ordinal);
        Assert.DoesNotContain("912345678", text, StringComparison.Ordinal);
        Assert.Contains("Number", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ToString_OriginalCell_DoesNotRevealTheRawValue()
    {
        string text = new OriginalCell(OriginalCellKind.Date, "36692.75").ToString();

        Assert.DoesNotContain("36692", text, StringComparison.Ordinal);
        Assert.Contains("Date", text, StringComparison.Ordinal);
    }
}
