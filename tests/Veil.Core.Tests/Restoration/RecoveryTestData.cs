using Veil.Core.Model;
using Veil.Core.Restoration;

namespace Veil.Core.Tests.Restoration;

/// <summary>Builders shared by the restoration tests. All values are fake.</summary>
internal static class RecoveryTestData
{
    /// <summary>Few iterations so that a test does not spend a second per key; the default count has its own test.</summary>
    public const int FastIterations = 1_000;

    public const string Password = "đúng-mật-khẩu-123";

    public static readonly DateTimeOffset CreatedAt = new(2026, 12, 21, 8, 30, 15, TimeSpan.Zero);

    public static RecoveryKey Key(Guid? id = null, DateTimeOffset? createdAt = null) =>
        new(
            id ?? Guid.NewGuid(),
            createdAt ?? CreatedAt,
            ["khach-hang.docx", "bang-luong.xlsx"],
            new Dictionary<string, RecoveryEntry>
            {
                ["[SĐT_001]"] = new("0912 345 678"),
                ["[EMAIL_001]"] = new("nguyen.van.a@example.com"),
                ["[STK_001]"] = new("1234567890123", new OriginalCell(OriginalCellKind.Number, "1234567890123")),
                ["[NGÀY_SINH_001]"] = new("15/06/2000", new OriginalCell(OriginalCellKind.Date, "36692.75")),
            });
}
