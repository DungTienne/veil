using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

/// <summary>
/// One code the AI bent, waiting for the user: the text the AI wrote, the pseudonym it probably is, the text around it, where it
/// stands, and the original value that would replace it (hidden behind bullets on request). It holds an original value, so it is
/// never logged and never part of a <c>ToString</c>.
/// </summary>
public sealed partial class RestoreFuzzyItemViewModel : ObservableObject
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _acceptLabelFormat = CompositeFormat.Parse(Strings.Restore_Review_Accept_Label_Format);
    private static readonly CompositeFormat _skipLabelFormat = CompositeFormat.Parse(Strings.Restore_Review_Skip_Label_Format);
    private static readonly CompositeFormat _fileLocationFormat = CompositeFormat.Parse(Strings.Restore_Review_FileLocation_Format);

    private const string OpeningMarks = "([{\"";
    private const string ClosingMarks = ".,;:!?)]}\u2026";

    private readonly string _original;
    private bool _hidden;

    internal RestoreFuzzyItemViewModel(
        string matchedText,
        string pseudonym,
        string original,
        FindingContext context,
        string? fileName,
        string? locationText,
        FuzzyItemId? fileItemId,
        int inputStart,
        bool hidden)
    {
        ArgumentNullException.ThrowIfNull(matchedText);
        ArgumentNullException.ThrowIfNull(pseudonym);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(context);

        MatchedText = matchedText;
        Pseudonym = pseudonym;
        _original = original;
        _hidden = hidden;
        FileItemId = fileItemId;
        InputStart = inputStart;
        ReasonText = FuzzyReasonFormatter.Describe(matchedText, pseudonym);
        // The context is trimmed, so a space is put back between the words and the code, but not before a closing mark or after an opening one.
        ContextBefore = (context.CutBefore ? "\u2026" : string.Empty) + context.Before + (context.Before.Length > 0 && !OpeningMarks.Contains(context.Before[^1]) ? " " : string.Empty);
        ContextAfter = (context.After.Length > 0 && !ClosingMarks.Contains(context.After[0]) ? " " : string.Empty) + context.After + (context.CutAfter ? "\u2026" : string.Empty);
        LocationText = fileName is null
            ? string.Empty
            : locationText is null
                ? fileName
                : string.Format(CultureInfo.CurrentCulture, _fileLocationFormat, fileName, locationText);
        AcceptLabel = string.Format(CultureInfo.CurrentCulture, _acceptLabelFormat, pseudonym);
        SkipLabel = string.Format(CultureInfo.CurrentCulture, _skipLabelFormat, pseudonym);
    }

    /// <summary>Gets the text the AI wrote, for example <c>[ Email_002 ]</c>.</summary>
    public string MatchedText { get; }

    /// <summary>Gets the pseudonym it is taken for, for example <c>[EMAIL_002]</c>.</summary>
    public string Pseudonym { get; }

    /// <summary>Gets how the AI bent the code, for example <c>Thiếu ngoặc, thiếu dấu</c>.</summary>
    public string ReasonText { get; }

    /// <summary>Gets the text before the code, with an ellipsis when it was cut.</summary>
    public string ContextBefore { get; }

    /// <summary>Gets the text after the code, with an ellipsis when it was cut.</summary>
    public string ContextAfter { get; }

    /// <summary>Gets the file and the place of the code (<c>DS.xlsx · KH_Q3!D14</c>); empty for a pasted text.</summary>
    public string LocationText { get; }

    /// <summary>Gets a value indicating whether <see cref="LocationText"/> has text.</summary>
    public bool HasLocation => LocationText.Length > 0;

    /// <summary>Gets the accessible name of the accept button.</summary>
    public string AcceptLabel { get; }

    /// <summary>Gets the accessible name of the skip button.</summary>
    public string SkipLabel { get; }

    /// <summary>Gets the original value that would replace the code, or bullets of the same length while values are hidden.</summary>
    public string ProposedText => _hidden ? ValueMask.Mask(_original) : _original;

    /// <summary>Gets the decision of the user.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPending), nameof(IsAccepted), nameof(IsSkipped))]
    public partial RestoreFuzzyDecision Decision { get; internal set; }

    /// <summary>Gets a value indicating whether nothing is decided yet.</summary>
    public bool IsPending => Decision == RestoreFuzzyDecision.Pending;

    /// <summary>Gets a value indicating whether the code will be replaced.</summary>
    public bool IsAccepted => Decision == RestoreFuzzyDecision.Accepted;

    /// <summary>Gets a value indicating whether the code stays as the AI wrote it.</summary>
    public bool IsSkipped => Decision == RestoreFuzzyDecision.Skipped;

    /// <summary>Gets the id the restore of files uses for this code; null for a pasted text.</summary>
    internal FuzzyItemId? FileItemId { get; }

    /// <summary>Gets where the code starts in the pasted text.</summary>
    internal int InputStart { get; }

    /// <summary>Gets the original value; only for the page to build the restored text from.</summary>
    internal string Original => _original;

    internal void SetHidden(bool hidden)
    {
        if (_hidden == hidden)
        {
            return;
        }

        _hidden = hidden;
        OnPropertyChanged(nameof(ProposedText));
    }

    // Choosing the decision that is already chosen takes it back, so a click can be undone.
    internal void Toggle(RestoreFuzzyDecision decision) =>
        Decision = Decision == decision ? RestoreFuzzyDecision.Pending : decision;

    /// <inheritdoc />
    public override string ToString() => $"RestoreFuzzyItemViewModel {{ Pseudonym = {Pseudonym}, Decision = {Decision} }}";
}
