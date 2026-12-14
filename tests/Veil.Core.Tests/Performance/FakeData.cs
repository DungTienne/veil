using System.Globalization;

namespace Veil.Core.Tests.Performance;

/// <summary>Fake texts for the large files: harmless filler, and values that look like phones, emails and ids (all made up).</summary>
internal static class FakeData
{
    private static readonly string[] _phonePrefixes = ["090", "091", "093", "097", "098", "032", "086"];

    // A few real province codes (Hà Nội, Đà Nẵng, TP.HCM, Hải Phòng): the citizen id check needs a valid one.
    private static readonly string[] _provinceCodes = ["001", "048", "079", "031"];

    private static readonly string[] _areas = ["Hà Nội", "Đà Nẵng", "Hồ Chí Minh", "Hải Phòng", "Cần Thơ", "Huế", "Nha Trang", "Vũng Tàu", "Đà Lạt", "Quy Nhơn"];

    private static readonly string[] _notes =
    [
        "Khách hàng thân thiết", "Cần gọi lại vào buổi chiều", "Đã gửi báo giá", "Chờ xác nhận hợp đồng", "Đã thanh toán đủ",
        "Yêu cầu hóa đơn đỏ", "Giao hàng trong tuần", "Khách mới", "Đang xử lý khiếu nại", "Hẹn gặp trực tiếp",
        "Đã hoàn tất thủ tục", "Chưa có phản hồi", "Cần bổ sung hồ sơ", "Gia hạn dịch vụ", "Tạm ngưng dịch vụ",
    ];

    /// <summary>The filler texts that cells reuse (the shared strings of a workbook).</summary>
    public static readonly string[] FillerPool = BuildFillerPool();

    /// <summary>A phone like <c>0912345678</c>, different for every <paramref name="n"/> within a large range.</summary>
    public static string Phone(long n) =>
        _phonePrefixes[(int)(n % _phonePrefixes.Length)] + (((n * 7919) + 1_000_003) % 10_000_000).ToString("D7", CultureInfo.InvariantCulture);

    /// <summary>An email at <c>example.com</c>.</summary>
    public static string Email(long n) => string.Create(CultureInfo.InvariantCulture, $"khach.hang{n}@example.com");

    /// <summary>A 12-digit citizen id with a valid structure (province, gender and century, birth year, serial).</summary>
    public static string CitizenId(long n) =>
        _provinceCodes[(int)(n % _provinceCodes.Length)]
        + (n % 2).ToString(CultureInfo.InvariantCulture)
        + (50 + (n % 49)).ToString("D2", CultureInfo.InvariantCulture)
        + ((n * 104_729) % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>The text of a cell or a paragraph that holds one sensitive value (a bare value or a value in a sentence).</summary>
    /// <param name="n">A number that makes the text different from others.</param>
    public static string Sensitive(long n)
    {
        long variant = n / 3;
        string value = (n % 3) switch
        {
            0 => Phone(variant),
            1 => Email(variant),
            _ => CitizenId(variant),
        };

        return (variant % 4) switch
        {
            0 => value,
            1 => $"Liên hệ: {value}",
            2 => $"{value} (đã xác nhận)",
            _ => $"Ghi chú - {value} - gọi sau 17h",
        };
    }

    /// <summary>A text with nothing sensitive in it.</summary>
    /// <param name="n">A number that picks the text; the same number gives the same text.</param>
    public static string Filler(long n) => n % 20 == 0
        ? string.Create(CultureInfo.InvariantCulture, $"Hồ sơ HS-{n % 10_000_000:D7}")
        : FillerPool[(int)((n * 7) % FillerPool.Length)];

    /// <summary>The area name of a row.</summary>
    public static string Area(long n) => _areas[(int)(n % _areas.Length)];

    private static string[] BuildFillerPool()
    {
        var pool = new List<string>();
        foreach (string area in _areas)
        {
            foreach (string note in _notes)
            {
                pool.Add($"{area} - {note}");
            }
        }

        return [.. pool];
    }
}
