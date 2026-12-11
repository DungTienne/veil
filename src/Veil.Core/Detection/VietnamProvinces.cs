namespace Veil.Core.Detection;

/// <summary>The official province codes of Vietnam (the first 3 digits of a CCCD), shared by detection and fake data.</summary>
internal static class VietnamProvinces
{
    private static readonly int[] _codes =
    [
        1, 2, 4, 6, 8, 10, 11, 12, 14, 15, 17, 19, 20, 22, 24, 25, 26, 27, 30, 31, 33, 34, 35, 36, 37, 38, 40, 42, 44,
        45, 46, 48, 49, 51, 52, 54, 56, 58, 60, 62, 64, 66, 67, 68, 70, 72, 74, 75, 77, 79, 80, 82, 83, 84, 86, 87,
        89, 91, 92, 93, 94, 95, 96,
    ];

    private static readonly bool[] _table = CreateTable(_codes);

    /// <summary>The 63 province codes, in ascending order.</summary>
    public static ReadOnlySpan<int> Codes => _codes;

    /// <summary>Checks whether a number is an official province code.</summary>
    /// <param name="code">The first 3 digits of a CCCD, as a number.</param>
    /// <returns><see langword="true"/> for an assigned province code.</returns>
    public static bool IsValid(int code) => (uint)code < (uint)_table.Length && _table[code];

    private static bool[] CreateTable(int[] codes)
    {
        var table = new bool[97];
        foreach (int code in codes)
        {
            table[code] = true;
        }

        return table;
    }
}
