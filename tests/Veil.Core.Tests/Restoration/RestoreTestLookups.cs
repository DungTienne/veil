using Veil.Core.Restoration;

namespace Veil.Core.Tests.Restoration;

/// <summary>Lookups shared by the matcher and restorer tests. All values are fake.</summary>
internal static class RestoreTestLookups
{
    public const string FirstPhone = "0912 345 678";

    public const string SecondPhone = "0987 654 321";

    public static PseudonymLookup Standard() => From(
        ("[SĐT_001]", FirstPhone),
        ("[SĐT_002]", SecondPhone),
        ("[SĐT_010]", "0900 000 010"),
        ("[EMAIL_001]", "nguyen.van.a@example.com"),
        ("[HỘ_CHIẾU_001]", "B1234567"),
        ("[KHACH_HANG_A_001]", "Công ty Minh Phát"),
        ("[A_001]", "Tổ A"),
        ("[IP_001]", "192.168.1.10"),
        ("[NGÀY_SINH_001]", "15/06/2000"));

    public static PseudonymLookup From(params (string Pseudonym, string Original)[] entries) =>
        PseudonymLookup.From(new RecoveryKey(
            Guid.NewGuid(),
            RecoveryTestData.CreatedAt,
            [],
            entries.ToDictionary(entry => entry.Pseudonym, entry => new RecoveryEntry(entry.Original), StringComparer.Ordinal)));
}
