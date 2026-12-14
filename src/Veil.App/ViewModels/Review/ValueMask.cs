namespace Veil.App.ViewModels.Review;

/// <summary>Hides sensitive text behind bullets for the "hide values" button; spaces stay, so the layout stays recognizable.</summary>
internal static class ValueMask
{
    private const char Bullet = '\u2022';

    /// <summary>Replaces every character that is not white space with a bullet.</summary>
    /// <param name="text">The text to hide.</param>
    /// <returns>The masked text, as long as the original.</returns>
    public static string Mask(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return string.Create(text.Length, text, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = char.IsWhiteSpace(source[i]) ? source[i] : Bullet;
            }
        });
    }
}
