using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Review;

/// <summary>
/// One place a value was found, as the detail pane lists it: where it is, the text around it and a checkbox. Created only
/// for the page of places the user opens; the data comes from the finding and is never logged.
/// </summary>
public sealed partial class OccurrenceViewModel : ObservableObject
{
    private const string Ellipsis = "\u2026";

    private readonly ValueGroupViewModel _group;
    private readonly Finding _finding;
    private readonly string _before;
    private readonly string _after;
    private bool _isHidden;

    /// <summary>Initializes the view model of one place.</summary>
    /// <param name="group">The value this place belongs to.</param>
    /// <param name="occurrence">The finding.</param>
    /// <param name="fileName">The name of the file the finding is in.</param>
    /// <param name="isHidden">Whether values are hidden at the moment.</param>
    internal OccurrenceViewModel(ValueGroupViewModel group, OccurrenceRef occurrence, string fileName, bool isHidden)
    {
        _group = group;
        _finding = occurrence.Finding;
        _isHidden = isHidden;
        FileName = fileName;
        LocationText = LocationFormatter.Format(_finding.Location);
        IsDeletedText = _finding.Location is DocxLocation { Content: DocxContent.DeletedText };
        _before = _finding.Context?.Before ?? string.Empty;
        _after = _finding.Context?.After ?? string.Empty;
        CutBefore = _finding.Context?.CutBefore ?? false;
        CutAfter = _finding.Context?.CutAfter ?? false;
    }

    /// <summary>Gets the name of the file the place is in.</summary>
    public string FileName { get; }

    /// <summary>Gets where the place is, for example <c>Sheet1!D15</c> or <c>Thân văn bản · đoạn 12</c>.</summary>
    public string LocationText { get; }

    /// <summary>Gets a value indicating whether the text was deleted with tracked changes (it is removed from the new file).</summary>
    public bool IsDeletedText { get; }

    /// <summary>Gets the note for deleted text, or null.</summary>
    public string? DeletedNote => IsDeletedText ? Strings.Review_Occurrence_Deleted_Text : null;

    /// <summary>Gets a value indicating whether the checkbox can be used (a value on the allowlist cannot be changed).</summary>
    public bool IsEnabled => !_group.IsAllowlisted;

    /// <summary>Gets the text before the value, with an ellipsis when the text goes on, and a space before the value.</summary>
    public string BeforeText => _before.Length == 0 && !CutBefore
        ? string.Empty
        : (CutBefore ? Ellipsis : string.Empty) + Shown(_before) + (_before.Length > 0 || CutBefore ? " " : string.Empty);

    /// <summary>Gets the value as it was found; bullets while values are hidden.</summary>
    public string ValueText => Shown(_finding.Value);

    /// <summary>Gets the text after the value, with a space before it and an ellipsis when the text goes on.</summary>
    public string AfterText => _after.Length == 0 && !CutAfter
        ? string.Empty
        : (_after.Length > 0 || CutAfter ? " " : string.Empty) + Shown(_after) + (CutAfter ? Ellipsis : string.Empty);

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

    /// <summary>Gets or sets a value indicating whether this place is replaced. Changing it makes the value "partial" when other places differ.</summary>
    public bool IsChecked
    {
        get => _group.IsOccurrenceSelected(_finding);
        set
        {
            if (_group.IsAllowlisted || value == IsChecked)
            {
                return;
            }

            _group.SetOccurrenceSelected(_finding, value);
        }
    }

    private bool CutBefore { get; }

    private bool CutAfter { get; }

    /// <summary>Tells the view that the checkbox may have changed because the value was changed as a whole.</summary>
    internal void RefreshSelection()
    {
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(IsEnabled));
    }

    /// <summary>Shows or hides the values of this place.</summary>
    /// <param name="isHidden">Whether values are hidden.</param>
    internal void SetHidden(bool isHidden)
    {
        if (_isHidden == isHidden)
        {
            return;
        }

        _isHidden = isHidden;
        OnPropertyChanged(nameof(BeforeText));
        OnPropertyChanged(nameof(ValueText));
        OnPropertyChanged(nameof(AfterText));
        OnPropertyChanged(nameof(ContextPieces));
    }

    private string Shown(string text) => _isHidden ? ValueMask.Mask(text) : text;
}

