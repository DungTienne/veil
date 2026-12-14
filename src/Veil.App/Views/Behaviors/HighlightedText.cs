using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Styling;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Rules;

namespace Veil.App.Views.Behaviors;

/// <summary>
/// Attached property that fills a <see cref="TextBlock"/> (or <see cref="SelectableTextBlock"/>) with the runs of
/// the cleaned text. Replacements are drawn like <c>.rep</c> in the mockup: accent-subtle background, accent-text
/// foreground, mono 13 semibold. Display only; no logic.
/// </summary>
public sealed class HighlightedText : AvaloniaObject
{
    /// <summary>Identifies the Pieces attached property.</summary>
    public static readonly AttachedProperty<IReadOnlyList<OutputPiece>?> PiecesProperty =
        AvaloniaProperty.RegisterAttached<HighlightedText, TextBlock, IReadOnlyList<OutputPiece>?>("Pieces");

    /// <summary>Identifies the HitPieces attached property: the sample text of the rule form, with the parts a rule found.</summary>
    public static readonly AttachedProperty<IReadOnlyList<PreviewPiece>?> HitPiecesProperty =
        AvaloniaProperty.RegisterAttached<HighlightedText, TextBlock, IReadOnlyList<PreviewPiece>?>("HitPieces");

    private static readonly AttachedProperty<bool> _isThemeHookedProperty =
        AvaloniaProperty.RegisterAttached<HighlightedText, TextBlock, bool>("IsThemeHooked");

    private const double ReplacementFontSize = 13;

    static HighlightedText()
    {
        PiecesProperty.Changed.AddClassHandler<TextBlock>((textBlock, _) => Rebuild(textBlock));
        HitPiecesProperty.Changed.AddClassHandler<TextBlock>((textBlock, _) => Rebuild(textBlock));
    }

    /// <summary>Gets the pieces shown by a text block.</summary>
    /// <param name="element">The text block.</param>
    public static IReadOnlyList<OutputPiece>? GetPieces(TextBlock element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(PiecesProperty);
    }

    /// <summary>Sets the pieces shown by a text block.</summary>
    /// <param name="element">The text block.</param>
    /// <param name="value">The pieces.</param>
    public static void SetPieces(TextBlock element, IReadOnlyList<OutputPiece>? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(PiecesProperty, value);
    }

    /// <summary>Gets the hit pieces shown by a text block.</summary>
    /// <param name="element">The text block.</param>
    public static IReadOnlyList<PreviewPiece>? GetHitPieces(TextBlock element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(HitPiecesProperty);
    }

    /// <summary>Sets the hit pieces shown by a text block.</summary>
    /// <param name="element">The text block.</param>
    /// <param name="value">The pieces.</param>
    public static void SetHitPieces(TextBlock element, IReadOnlyList<PreviewPiece>? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(HitPiecesProperty, value);
    }

    private static void Rebuild(TextBlock textBlock)
    {
        // Brushes come from theme resources, so the runs are rebuilt when the theme variant changes.
        if (!textBlock.GetValue(_isThemeHookedProperty))
        {
            textBlock.SetValue(_isThemeHookedProperty, true);
            textBlock.ActualThemeVariantChanged += (_, _) => Rebuild(textBlock);
        }

        var inlines = textBlock.Inlines ??= [];
        inlines.Clear();

        var theme = textBlock.ActualThemeVariant;
        if (GetHitPieces(textBlock) is { } hitPieces)
        {
            // The block is already mono, so a hit only gets the replacement colors and weight.
            foreach (var piece in hitPieces)
            {
                var run = new Run(piece.Text);
                if (piece.IsHit)
                {
                    run.Background = FindResource<IBrush>(textBlock, "VeilAccentSubtleBrush", theme);
                    run.Foreground = FindResource<IBrush>(textBlock, "VeilAccentTextBrush", theme);
                    run.FontWeight = FontWeight.SemiBold;
                }

                inlines.Add(run);
            }

            return;
        }

        if (GetPieces(textBlock) is not { } pieces)
        {
            return;
        }

        foreach (var piece in pieces)
        {
            var run = new Run(piece.Text);
            if (piece.IsReplacement)
            {
                run.Background = FindResource<IBrush>(textBlock, "VeilAccentSubtleBrush", theme);
                run.Foreground = FindResource<IBrush>(textBlock, "VeilAccentTextBrush", theme);
                run.FontFamily = FindResource<FontFamily>(textBlock, "VeilMonoFontFamily", theme) ?? run.FontFamily;
                run.FontSize = ReplacementFontSize;
                run.FontWeight = FontWeight.SemiBold;
            }

            inlines.Add(run);
        }
    }

    private static T? FindResource<T>(TextBlock textBlock, string key, ThemeVariant theme)
        where T : class =>
        textBlock.TryFindResource(key, theme, out var resource) ? resource as T : null;
}
