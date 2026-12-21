using System.Buffers;

namespace Veil.Core.Restoration;

/// <summary>Walks over the codes of a text; see <see cref="TokenMatcher.EnumerateMatches"/>. It does not allocate.</summary>
public ref struct TokenMatchEnumerator
{
    // IndexOfAnyInRange allocates on every call (measured on .NET 10), so the digits are a SearchValues set.
    private static readonly SearchValues<char> _digits = SearchValues.Create("0123456789");

    private readonly TokenMatcher _matcher;
    private readonly ReadOnlySpan<char> _text;
    private int _position;
    private int _lastEnd;

    internal TokenMatchEnumerator(TokenMatcher matcher, ReadOnlySpan<char> text)
    {
        _matcher = matcher;
        _text = text;
        _position = matcher.IsEmpty ? text.Length : 0;
        _lastEnd = 0;
        Current = default;
    }

    /// <summary>Gets the current match.</summary>
    public TokenMatch Current { get; private set; }

    /// <summary>Gets this enumerator, so that it can be used in <c>foreach</c>.</summary>
    /// <returns>This enumerator.</returns>
    public readonly TokenMatchEnumerator GetEnumerator() => this;

    /// <summary>Moves to the next code.</summary>
    /// <returns><see langword="false"/> when there is none left.</returns>
    public bool MoveNext()
    {
        while (_position < _text.Length)
        {
            // A code always ends in a number, so text without digits is skipped by one vectorized search.
            int offset = _text[_position..].IndexOfAny(_digits);
            if (offset < 0)
            {
                _position = _text.Length;
                return false;
            }

            int digitStart = _position + offset;
            int digitEnd = digitStart + 1;
            while (digitEnd < _text.Length && char.IsAsciiDigit(_text[digitEnd]))
            {
                digitEnd++;
            }

            if (_matcher.TryMatchAt(_text, digitStart, digitEnd, _lastEnd, out TokenMatch match))
            {
                Current = match;
                _lastEnd = match.Start + match.Length;
                _position = Math.Max(digitEnd, _lastEnd);
                return true;
            }

            _position = digitEnd;
        }

        return false;
    }
}
