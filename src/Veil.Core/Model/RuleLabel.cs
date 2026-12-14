using System.Text;
using Veil.Core.Detection;

namespace Veil.Core.Model;

/// <summary>Builds the default label of a user-defined rule from its name.</summary>
public static class RuleLabel
{
    /// <summary>
    /// Turns a rule name into a label: diacritics removed (<c>đ</c> becomes <c>D</c>), upper case, every run of
    /// characters that are not letters or digits becomes one <c>_</c>, and no <c>_</c> at either end.
    /// For example <c>Người liên hệ</c> becomes <c>NGUOI_LIEN_HE</c>.
    /// </summary>
    /// <param name="name">The rule name.</param>
    /// <returns>The label, or null when the name has no letter or digit.</returns>
    public static string? FromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        // Fold already drops diacritics and maps đ to d; only upper-casing is left.
        string folded = TextNormalizer.Fold(name.AsSpan());
        var builder = new StringBuilder(folded.Length);
        bool pendingSeparator = false;
        foreach (char ch in folded)
        {
            if (char.IsLetterOrDigit(ch))
            {
                if (pendingSeparator && builder.Length > 0)
                {
                    builder.Append('_');
                }

                pendingSeparator = false;
                builder.Append(char.ToUpperInvariant(ch));
            }
            else
            {
                pendingSeparator = true;
            }
        }

        return builder.Length == 0 ? null : builder.ToString();
    }
}
