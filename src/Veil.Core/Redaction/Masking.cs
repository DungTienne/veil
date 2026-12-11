using Veil.Core.Model;

namespace Veil.Core.Redaction;

/// <summary>Replaces letters and digits with <c>*</c> and keeps every other character (spaces, dots, dashes, @, parentheses, +).</summary>
internal static class Masking
{
    private const char MaskChar = '*';

    // Below this many letters/digits at least half must be masked; the usual 3 + 3 phone rule would show most of a short number.
    private const int ShortLength = 10;

    /// <summary>Masks every letter and digit.</summary>
    /// <param name="value">The value to mask.</param>
    /// <returns>A string of the same length.</returns>
    public static string MaskAll(string value) => Apply(value, 0, value.Length, 0, 0);

    /// <summary>Masks a value but keeps some letters or digits visible, depending on its kind.</summary>
    /// <param name="kind">The kind of data.</param>
    /// <param name="value">The value to mask.</param>
    /// <returns>A string of the same length.</returns>
    public static string MaskPartial(FindingKind kind, string value)
    {
        switch (kind)
        {
            case FindingKind.Phone:
                return Apply(value, 0, value.Length, 3, 3);
            case FindingKind.CitizenId:
            case FindingKind.LegacyId:
                return Apply(value, 0, value.Length, 0, 3);
            case FindingKind.Email:
                // Split at the last '@': the local part may contain quoted '@', the domain never does.
                int at = value.LastIndexOf('@');
                return at < 0
                    ? Apply(value, 0, value.Length, 1, 1)
                    : Apply(value, 0, at, 1, 0);
            default:
                return Apply(value, 0, value.Length, 1, 1);
        }
    }

    // Masks the letters/digits inside [start, start + length), keeping the first keepFirst and last keepLast of them.
    // Everything outside the range is copied as is. One allocation.
    private static string Apply(string value, int start, int length, int keepFirst, int keepLast)
    {
        if (value.Length == 0)
        {
            return value;
        }

        ReadOnlySpan<char> range = value.AsSpan(start, length);
        int total = 0;
        foreach (char ch in range)
        {
            if (char.IsLetterOrDigit(ch))
            {
                total++;
            }
        }

        // 2 or fewer letters/digits: nothing can be shown without exposing at least half of the value.
        int budget = total <= 2 ? 0 : (total < ShortLength ? total / 2 : total);
        while (keepFirst + keepLast > budget)
        {
            if (keepFirst > keepLast)
            {
                keepFirst--;
            }
            else
            {
                keepLast--;
            }
        }

        return string.Create(value.Length, (value, start, length, keepFirst, keepLast, total), static (buffer, state) =>
        {
            state.value.AsSpan().CopyTo(buffer);
            int seen = 0;
            for (int i = state.start; i < state.start + state.length; i++)
            {
                if (!char.IsLetterOrDigit(buffer[i]))
                {
                    continue;
                }

                seen++;
                bool keep = seen <= state.keepFirst || seen > state.total - state.keepLast;
                if (!keep)
                {
                    buffer[i] = MaskChar;
                }
            }
        });
    }
}
