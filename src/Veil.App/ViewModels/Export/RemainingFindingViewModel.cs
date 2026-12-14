using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.ViewModels.Review;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Export;

/// <summary>
/// One value that the check found in a new file and that was not replaced, as the list of the export screen shows it: its
/// kind, where it is, and the text around it. The value and the text around it are hidden behind bullets on request; they are
/// never logged.
/// </summary>
public sealed partial class RemainingFindingViewModel : ObservableObject
{
    private const string Ellipsis = "…";

    private readonly Finding _finding;
    private readonly string _before;
    private readonly string _after;
    private readonly bool _cutBefore;
    private readonly bool _cutAfter;
    private bool _isHidden;

    /// <summary>Initializes the view model of one finding.</summary>
    /// <param name="finding">The finding in the new file.</param>
    /// <param name="chip">The chip of the kind.</param>
    /// <param name="isHidden">Whether values are hidden at the moment.</param>
    internal RemainingFindingViewModel(Finding finding, KindChip chip, bool isHidden)
    {
        _finding = finding;
        _isHidden = isHidden;
        Chip = chip;
        LocationText = LocationFormatter.Format(finding.Location);
        _before = finding.Context?.Before ?? string.Empty;
        _after = finding.Context?.After ?? string.Empty;
        _cutBefore = finding.Context?.CutBefore ?? false;
        _cutAfter = finding.Context?.CutAfter ?? false;
    }

    /// <summary>Gets the chip of the kind (icon and name).</summary>
    public KindChip Chip { get; }

    /// <summary>Gets where the value is in the new file, for example <c>Sheet1!D15</c> or <c>Thân văn bản · đoạn 12</c>.</summary>
    public string LocationText { get; }

    /// <summary>Gets the value as it is in the new file; bullets while values are hidden.</summary>
    public string ValueText => Shown(_finding.Value);

    /// <summary>Gets the text before the value, with an ellipsis when the text goes on, and a space before the value.</summary>
    public string BeforeText => _before.Length == 0 && !_cutBefore
        ? string.Empty
        : (_cutBefore ? Ellipsis : string.Empty) + Shown(_before) + (_before.Length > 0 || _cutBefore ? " " : string.Empty);

    /// <summary>Gets the text after the value, with a space before it and an ellipsis when the text goes on.</summary>
    public string AfterText => _after.Length == 0 && !_cutAfter
        ? string.Empty
        : (_after.Length > 0 || _cutAfter ? " " : string.Empty) + Shown(_after) + (_cutAfter ? Ellipsis : string.Empty);

    /// <summary>Gets the three parts as pieces for the highlighting text block; the value is the highlighted piece.</summary>
    public IReadOnlyList<OutputPiece> ContextPieces
    {
        get
        {
            var pieces = new List<OutputPiece>(3);
            if (BeforeText.Length > 0)
            {
                pieces.Add(new OutputPiece(BeforeText, IsReplacement: false));
            }

            pieces.Add(new OutputPiece(ValueText, IsReplacement: true, _finding.Kind));
            if (AfterText.Length > 0)
            {
                pieces.Add(new OutputPiece(AfterText, IsReplacement: false));
            }

            return pieces;
        }
    }

    /// <summary>Shows or hides the value and its context.</summary>
    /// <param name="isHidden">Whether values are hidden.</param>
    internal void SetHidden(bool isHidden)
    {
        if (_isHidden == isHidden)
        {
            return;
        }

        _isHidden = isHidden;
        OnPropertyChanged(nameof(ValueText));
        OnPropertyChanged(nameof(BeforeText));
        OnPropertyChanged(nameof(AfterText));
        OnPropertyChanged(nameof(ContextPieces));
    }

    private string Shown(string text) => _isHidden ? ValueMask.Mask(text) : text;
}
