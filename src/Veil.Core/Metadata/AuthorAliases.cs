using System.Globalization;
using Veil.Core.Detection;

namespace Veil.Core.Metadata;

/// <summary>
/// Replaces the names of people with numbered aliases ("Tác giả 1" and the initials "TG1"), so that a comment thread still
/// shows who wrote what without naming anyone. One instance serves one file: the number follows the order in which a name
/// first appears, and the same name always gets the same number.
/// </summary>
/// <remarks>
/// The aliases are fixed labels of the product, not UI strings, like <c>DefaultLabels</c>. Names are compared without case,
/// diacritics and extra spaces, so "Nguyễn  An" and "nguyen an" are one person.
/// </remarks>
internal sealed class AuthorAliases
{
    internal const string NamePrefix = "Tác giả ";
    internal const string InitialsPrefix = "TG";

    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);

    /// <summary>The alias of a name, e.g. "Tác giả 2". A name seen for the first time gets the next number.</summary>
    /// <param name="author">The real name; not blank.</param>
    public string NameFor(string author) => NamePrefix + NumberOf(author).ToString(CultureInfo.InvariantCulture);

    /// <summary>The initials of the alias of a name, e.g. "TG2".</summary>
    /// <param name="author">The real name; not blank.</param>
    public string InitialsFor(string author) => InitialsPrefix + NumberOf(author).ToString(CultureInfo.InvariantCulture);

    private int NumberOf(string author)
    {
        string key = TextNormalizer.Fold(string.Join(' ', author.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        if (!_numbers.TryGetValue(key, out int number))
        {
            number = _numbers.Count + 1;
            _numbers[key] = number;
        }

        return number;
    }
}
