using System.Globalization;
using System.Text;

namespace Veil.Core.Documents.Xlsx;

/// <summary>Rules for the external targets of hyperlinks that are scanned and rewritten.</summary>
internal static class HyperlinkTargets
{
    private static readonly string[] _scannedSchemes = ["mailto:", "tel:", "http://", "https://"];

    /// <summary>True for the targets that can hold personal data: <c>mailto:</c>, <c>tel:</c>, <c>http://</c> and <c>https://</c>.</summary>
    /// <param name="target">The target as written in the relationship.</param>
    public static bool IsScanned(string target)
    {
        ArgumentNullException.ThrowIfNull(target);

        foreach (string scheme in _scannedSchemes)
        {
            if (target.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Turns the edited text of a target back into a URI. Characters that a URI may not hold (for example the brackets of a
    /// label such as <c>[PHONE]</c>) are percent-encoded, so the relationship is always valid.
    /// </summary>
    /// <param name="text">The new target text.</param>
    public static Uri ToUri(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out Uri? direct) && IsPlainUri(text))
        {
            return direct;
        }

        var builder = new StringBuilder(text.Length + 8);
        foreach (byte value in Encoding.UTF8.GetBytes(text))
        {
            char ch = (char)value;
            if (value < 0x80 && IsAllowed(ch))
            {
                builder.Append(ch);
            }
            else
            {
                builder.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        // Some schemes insist on a shape the new text no longer has (mailto: wants an address). The link is dead anyway
        // once its value is redacted, so fall back to a plain relative reference instead of failing the whole file.
        return Uri.TryCreate(builder.ToString(), UriKind.RelativeOrAbsolute, out Uri? escaped)
            ? escaped
            : new Uri(Uri.EscapeDataString(text), UriKind.Relative);
    }

    private static bool IsPlainUri(string text)
    {
        foreach (char ch in text)
        {
            if (ch >= 0x80 || !IsAllowed(ch))
            {
                return false;
            }
        }

        return true;
    }

    // Unreserved and reserved characters of RFC 3986, plus an existing percent escape.
    private static bool IsAllowed(char ch) =>
        char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' or '_' or '~' or ':' or '/' or '?' or '#' or '@' or '!' or '$'
            or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=' or '%';
}
