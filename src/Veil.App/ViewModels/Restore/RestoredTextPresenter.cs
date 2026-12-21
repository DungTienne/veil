using Veil.App.ViewModels.Review;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

/// <summary>
/// Turns the result of <see cref="TextRestorer"/> into what a screen shows: runs with the restored values marked, and one row per bent
/// code. Shared by the text mode of the Restore page and the restore area of the paste text page, so both look and behave the same.
/// The pieces and rows hold original values: never log them.
/// </summary>
internal static class RestoredTextPresenter
{
    /// <summary>Draws the restored values as highlighted runs; hidden values are bullets of the same length, so the text keeps its shape.</summary>
    /// <param name="result">The result of the restore.</param>
    /// <param name="hideValues">Whether the restored values are hidden behind bullets.</param>
    /// <returns>The runs, in order; empty when the text is empty.</returns>
    public static IReadOnlyList<OutputPiece> BuildPieces(TextRestoreResult result, bool hideValues)
    {
        ArgumentNullException.ThrowIfNull(result);

        string text = result.Text;
        var pieces = new List<OutputPiece>(result.Restored.Count * 2 + 1);
        int position = 0;
        foreach (RestoredSpan span in result.Restored)
        {
            if (span.Start < position || span.Start + span.Length > text.Length)
            {
                continue;
            }

            if (span.Start > position)
            {
                pieces.Add(new OutputPiece(text[position..span.Start], IsReplacement: false));
            }

            string value = text.Substring(span.Start, span.Length);
            pieces.Add(new OutputPiece(hideValues ? ValueMask.Mask(value) : value, IsReplacement: true));
            position = span.Start + span.Length;
        }

        if (position < text.Length)
        {
            pieces.Add(new OutputPiece(text[position..], IsReplacement: false));
        }

        return pieces;
    }

    /// <summary>Makes a row for each bent code that the lookup can restore, in text order.</summary>
    /// <param name="pending">The bent codes of the first restore.</param>
    /// <param name="lookup">The lookup that holds the original values.</param>
    /// <param name="hideValues">Whether the proposed values start hidden.</param>
    /// <returns>The rows.</returns>
    public static List<RestoreFuzzyItemViewModel> BuildItems(IReadOnlyList<PendingFuzzyMatch> pending, PseudonymLookup lookup, bool hideValues)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(lookup);

        var items = new List<RestoreFuzzyItemViewModel>(pending.Count);
        foreach (PendingFuzzyMatch match in pending)
        {
            if (lookup.TryGetEntry(match.Pseudonym, out RecoveryEntry? entry))
            {
                items.Add(new RestoreFuzzyItemViewModel(
                    match.MatchedText,
                    match.Pseudonym,
                    entry.Original,
                    match.Context,
                    fileName: null,
                    locationText: null,
                    fileItemId: null,
                    match.InputStart,
                    hideValues));
            }
        }

        return items;
    }

    /// <summary>Gets the acceptance that takes the bent codes the user accepted.</summary>
    /// <param name="items">The rows of the bent codes.</param>
    /// <returns>The acceptance to pass to <see cref="TextRestorer.Restore"/>.</returns>
    public static FuzzyAcceptance Acceptance(IEnumerable<RestoreFuzzyItemViewModel> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return FuzzyAcceptance.Only(items.Where(static item => item.IsAccepted).Select(static item => item.InputStart));
    }
}
