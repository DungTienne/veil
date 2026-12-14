using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;
using Veil.Core.Model;
using Veil.Core.Pipeline;

namespace Veil.App.ViewModels.Review;

/// <summary>
/// One row of the review table: a value that was found, with everything the table and the detail pane show about it, and
/// the decision of the user (replace everything, leave it, replace some places only). A value on the allowlist is left alone
/// and cannot be changed. The value is sensitive: nothing here is ever logged.
/// </summary>
public sealed partial class ValueGroupViewModel : ObservableObject
{
    private const int PageSize = 50;
    private const int ListedPlaces = 2;
    private const int MaxMaskedLength = 64;

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _summaryFormat = CompositeFormat.Parse(Strings.Review_Group_Summary_Format);
    private static readonly CompositeFormat _sheetsFormat = CompositeFormat.Parse(Strings.Review_Group_Places_Sheets_Format);
    private static readonly CompositeFormat _partsFormat = CompositeFormat.Parse(Strings.Review_Group_Places_Parts_Format);
    private static readonly CompositeFormat _mixedFormat = CompositeFormat.Parse(Strings.Review_Group_Places_Mixed_Format);
    private static readonly CompositeFormat _filesFormat = CompositeFormat.Parse(Strings.Review_Group_Files_Format);
    private static readonly CompositeFormat _whereMoreFormat = CompositeFormat.Parse(Strings.Review_Group_WhereMore_Format);
    private static readonly CompositeFormat _otherSpellingsFormat = CompositeFormat.Parse(Strings.Review_Group_OtherSpellings_Format);
    private static readonly CompositeFormat _partialFormat = CompositeFormat.Parse(Strings.Review_Group_Partial_Format);
    private static readonly CompositeFormat _rangeFormat = CompositeFormat.Parse(Strings.Review_Group_OccurrenceRange_Format);

    private readonly ValueGroup _data;
    private readonly IReadOnlyList<string> _fileNames;
    private readonly string _placeSummary;

    // The decision. By default every place is replaced; the exceptions are the places that differ from the default, so that a
    // value of thousands of places costs nothing until the user changes one of them.
    private bool _defaultSelected = true;
    private HashSet<Finding>? _exceptions;
    private bool _isAllowlisted;
    private RedactionOptions? _override;
    private string? _computedPreview;
    private bool _isHidden;
    private int _loadedOccurrences;

    /// <summary>Initializes the row of a value.</summary>
    /// <param name="data">The findings of the value.</param>
    /// <param name="chip">The chip of the kind (shared by the rows of the same kind and rule).</param>
    /// <param name="ruleName">The name of the rule that found the value.</param>
    /// <param name="ruleMethod">The redaction method of the rule, or null when the rule is unknown.</param>
    /// <param name="fileNames">The names of the files of the review, by position.</param>
    /// <param name="isHidden">Whether values are hidden at the moment.</param>
    internal ValueGroupViewModel(
        ValueGroup data,
        KindChip chip,
        string ruleName,
        RedactionMethod? ruleMethod,
        IReadOnlyList<string> fileNames,
        bool isHidden)
    {
        _data = data;
        _fileNames = fileNames;
        _isHidden = isHidden;
        KindChip = chip;
        RuleName = ruleName;
        RuleMethod = ruleMethod;
        Count = data.Count;
        CountText = FileSizeFormatter.FormatCount(data.Count);
        FileCount = data.FileIndexes.Length;
        PlaceCount = data.Places.Count;
        ReasonLines = EvidenceFormatter.Reasons(data.Kind, data.Evidence, data.DisplayValue, ruleName);
        WhereText = BuildWhereText(data.Places);
        _placeSummary = BuildPlaceSummary(data);
        SummaryText = string.Format(
            CultureInfo.CurrentCulture,
            _summaryFormat,
            CountText,
            _placeSummary,
            string.Format(CultureInfo.CurrentCulture, _filesFormat, FileCount));
    }

    /// <summary>Gets the chip of the kind of the value; a custom value is named after its rule.</summary>
    public KindChip KindChip { get; }

    /// <summary>Gets the name of the rule that found the value.</summary>
    public string RuleName { get; }

    /// <summary>Gets the redaction method of the rule that found the value, or null when the rule is unknown.</summary>
    public RedactionMethod? RuleMethod { get; }

    /// <summary>Gets the name of the redaction method of the rule, for the line "by the rule: ...".</summary>
    public string RuleMethodText => OverrideChoice.For(RuleMethod).Text;

    /// <summary>Gets how many times the value was found.</summary>
    public int Count { get; }

    /// <summary>Gets <see cref="Count"/> with the thousands separator.</summary>
    public string CountText { get; }

    /// <summary>Gets the number of files the value was found in.</summary>
    public int FileCount { get; }

    /// <summary>Gets the number of sheets or parts the value was found in.</summary>
    public int PlaceCount { get; }

    /// <summary>Gets the first two places and the number of the rest, for example <c>KH_HaNoi, KH_HCM +6</c>.</summary>
    public string WhereText { get; }

    /// <summary>Gets the line of the detail pane: <c>Xuất hiện 512 lần · 8 sheet · 2 file</c>.</summary>
    public string SummaryText { get; }

    /// <summary>Gets the other spellings that were grouped with this value: <c>gom cả dạng 912345678, +84912345678</c>; null when there are none.</summary>
    public string? OtherSpellingsText => _data.OtherSpellings.Count == 0
        ? null
        : string.Format(CultureInfo.CurrentCulture, _otherSpellingsFormat, string.Join(Strings.Common_ListSeparator_Text, _data.OtherSpellings.Select(Shown)));

    /// <summary>Gets a value indicating whether <see cref="OtherSpellingsText"/> has text.</summary>
    public bool HasOtherSpellings => _data.OtherSpellings.Count > 0;

    /// <summary>Gets the value as it is written most often; bullets while values are hidden.</summary>
    public string DisplayValue => Shown(_data.DisplayValue);

    /// <summary>Gets how sure the detection is.</summary>
    public Confidence Confidence => _data.Confidence;

    /// <summary>Gets a value indicating whether the confidence is high.</summary>
    public bool IsHighConfidence => _data.Confidence == Confidence.High;

    /// <summary>Gets the confidence as text.</summary>
    public string ConfidenceText => IsHighConfidence ? Strings.Review_Confidence_High_Text : Strings.Review_Confidence_Medium_Text;

    /// <summary>Gets why the value was found, one line per reason.</summary>
    public IReadOnlyList<string> ReasonLines { get; }

    /// <summary>Gets a value indicating whether a reason is known.</summary>
    public bool HasReasons => ReasonLines.Count > 0;

    /// <summary>Gets what will happen to the value.</summary>
    public ValueGroupState State
    {
        get
        {
            if (_isAllowlisted)
            {
                return ValueGroupState.Allowlisted;
            }

            int selected = SelectedCount;
            return selected == 0 ? ValueGroupState.Skip : selected == Count ? ValueGroupState.Process : ValueGroupState.Partial;
        }
    }

    /// <summary>Gets a value indicating whether every place is replaced.</summary>
    public bool IsProcess => State == ValueGroupState.Process;

    /// <summary>Gets a value indicating whether the value is left alone.</summary>
    public bool IsSkip => State == ValueGroupState.Skip;

    /// <summary>Gets a value indicating whether only some places are replaced.</summary>
    public bool IsPartial => State == ValueGroupState.Partial;

    /// <summary>Gets a value indicating whether the value is on the allowlist.</summary>
    public bool IsAllowlisted => _isAllowlisted;

    /// <summary>Gets a value indicating whether the table shows the result of the replacement (some place is replaced).</summary>
    public bool ShowsResult => State is ValueGroupState.Process or ValueGroupState.Partial;

    /// <summary>Gets the number of places that are replaced (0 for a value on the allowlist).</summary>
    public int SelectedCount
    {
        get
        {
            if (_isAllowlisted)
            {
                return 0;
            }

            int exceptions = _exceptions?.Count ?? 0;
            return _defaultSelected ? Count - exceptions : exceptions;
        }
    }

    /// <summary>
    /// Gets or sets the checkbox of the row: checked when every place is replaced, unchecked when none is, and null when only some
    /// are. Setting it selects or unselects every place.
    /// </summary>
    public bool? IsChecked
    {
        get => State switch
        {
            ValueGroupState.Process => true,
            ValueGroupState.Partial => null,
            _ => false,
        };
        set
        {
            if (value is not null)
            {
                SetAllSelected(value.Value);
            }
        }
    }

    /// <summary>Gets the note of a value that is only partly replaced: <c>Một phần · 3/5 vị trí</c>; null otherwise.</summary>
    public string? StatusText => State == ValueGroupState.Partial
        ? string.Format(CultureInfo.CurrentCulture, _partialFormat, SelectedCount, Count)
        : null;

    /// <summary>Gets the column "result after processing": what the value becomes, "Giữ nguyên" when it is left alone, "Ngoại lệ" on the allowlist.</summary>
    public string PreviewText => State switch
    {
        ValueGroupState.Allowlisted => Strings.Review_Preview_Allowlisted_Text,
        ValueGroupState.Skip => Strings.Review_Preview_Keep_Text,
        _ => _computedPreview ?? string.Empty,
    };

    /// <summary>Gets a value indicating whether the preview is only an example (fake data is drawn at random for every export).</summary>
    public bool IsExamplePreview => ShowsResult && _computedPreview is not null && EffectiveMethod == RedactionMethod.Fake;

    /// <summary>Gets the tooltip that explains an example preview, or null.</summary>
    public string? PreviewToolTip => IsExamplePreview ? Strings.Review_Preview_Example_Tooltip : null;

    /// <summary>Gets the redaction method that will be used: the one chosen for this value, or the one of the rule.</summary>
    public RedactionMethod? EffectiveMethod => _override?.Method ?? RuleMethod;

    /// <summary>Gets or sets how this value is handled: the method of the rule (<see cref="OverrideChoice.Method"/> null) or one chosen method.</summary>
    public OverrideChoice OverrideChoice
    {
        get => OverrideChoice.For(_override?.Method);
        set
        {
            RedactionOptions? options = value?.Method is { } method ? new RedactionOptions(method) : null;
            if (_isAllowlisted || Equals(options, _override))
            {
                return;
            }

            _override = options;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasOverride));
            OnPropertyChanged(nameof(IsExamplePreview));
            OnPropertyChanged(nameof(PreviewToolTip));
            Changed?.Invoke(this);
        }
    }

    /// <summary>Gets a value indicating whether the user chose a method for this value.</summary>
    public bool HasOverride => _override is not null;

    /// <summary>Gets the places loaded into the detail pane so far, in export order.</summary>
    public ObservableCollection<OccurrenceViewModel> Occurrences { get; } = [];

    /// <summary>Gets <c>1-50 / 512</c>: which places the detail pane shows; empty before the first page is loaded.</summary>
    public string OccurrenceRangeText => _loadedOccurrences == 0
        ? string.Empty
        : string.Format(CultureInfo.CurrentCulture, _rangeFormat, 1, FileSizeFormatter.FormatCount(_loadedOccurrences), CountText);

    /// <summary>Gets a value indicating whether more places can be loaded.</summary>
    public bool HasMoreOccurrences => _loadedOccurrences < Count;

    /// <summary>Gets a value indicating whether the file name should be shown with a place (the review has more than one file).</summary>
    public bool ShowFileNames => _fileNames.Count > 1;

    /// <summary>Gets the groups this one was built from, for the owner.</summary>
    internal ValueGroup Data => _data;

    /// <summary>Gets the key of the group.</summary>
    internal ValueGroupKey Key => _data.Key;

    /// <summary>Gets the value as it is written most often, never masked (the search and the allowlist use it).</summary>
    internal string RawValue => _data.DisplayValue;

    /// <summary>Gets or sets what is called after the user changed the decision; the owner updates its counts and the preview.</summary>
    internal Action<ValueGroupViewModel>? Changed { get; set; }

    /// <summary>Gets the redaction options the user chose for this value, or null.</summary>
    internal RedactionOptions? Override => _override;

    /// <summary>Replaces every place or none of them.</summary>
    /// <param name="selected">True to replace every place.</param>
    internal void SetAllSelected(bool selected)
    {
        if (_isAllowlisted || (_defaultSelected == selected && _exceptions is null))
        {
            return;
        }

        _defaultSelected = selected;
        _exceptions = null;
        DecisionChanged();
    }

    /// <summary>Tells whether the place of a finding is replaced.</summary>
    /// <param name="finding">A finding of this value.</param>
    /// <returns>True when the place is replaced and the value is not on the allowlist.</returns>
    internal bool IsOccurrenceSelected(Finding finding) =>
        !_isAllowlisted && (_defaultSelected ^ (_exceptions?.Contains(finding) ?? false));

    /// <summary>Tells whether any place of the value in a file is replaced.</summary>
    /// <param name="fileIndex">Position of a file that holds the value.</param>
    /// <returns>True when a place of the value in that file will be replaced.</returns>
    internal bool HasSelectedPlaceIn(int fileIndex)
    {
        if (SelectedCount == 0)
        {
            return false;
        }

        // Without exceptions every place is replaced (the count is above 0, so the default is "replace").
        if (_exceptions is null)
        {
            return true;
        }

        foreach (OccurrenceRef occurrence in _data.Occurrences)
        {
            if (occurrence.FileIndex == fileIndex && IsOccurrenceSelected(occurrence.Finding))
            {
                return true;
            }
        }

        return false;
    }
    /// <summary>Replaces or leaves one place.</summary>
    /// <param name="finding">A finding of this value.</param>
    /// <param name="selected">True to replace the place.</param>
    internal void SetOccurrenceSelected(Finding finding, bool selected)
    {
        if (_isAllowlisted || IsOccurrenceSelected(finding) == selected)
        {
            return;
        }

        // The place now differs from the default or no longer does.
        if (_exceptions is not null && _exceptions.Remove(finding))
        {
            if (_exceptions.Count == 0)
            {
                _exceptions = null;
            }
        }
        else
        {
            (_exceptions ??= new HashSet<Finding>(ReferenceEqualityComparer.Instance)).Add(finding);
        }

        DecisionChanged();
    }

    /// <summary>Marks the value as being on the allowlist, or takes it off again. The decision about its places is kept.</summary>
    /// <param name="isAllowlisted">Whether the value is on the allowlist.</param>
    internal void SetAllowlisted(bool isAllowlisted)
    {
        if (_isAllowlisted == isAllowlisted)
        {
            return;
        }

        _isAllowlisted = isAllowlisted;
        NotifyDecision();
        OnPropertyChanged(nameof(OverrideChoice));
    }

    /// <summary>Gets what must be kept of the decision when the review is built again.</summary>
    /// <returns>The decision, or null when the value is in its default state (every place replaced, no method chosen).</returns>
    internal GroupDecision? SnapshotDecision() =>
        _defaultSelected && _exceptions is null && _override is null
            ? null
            : new GroupDecision(_defaultSelected, _exceptions is null ? null : [.. _exceptions], _override);

    /// <summary>Takes back a decision after the review was built again.</summary>
    /// <param name="decision">The decision of the same value before.</param>
    internal void Restore(GroupDecision decision)
    {
        _defaultSelected = decision.DefaultSelected;
        _override = decision.Override;
        _exceptions = null;
        if (decision.Exceptions is { Count: > 0 } exceptions)
        {
            // Only the places that are still there count: a removed file takes its exceptions with it.
            var remaining = new HashSet<Finding>(ReferenceEqualityComparer.Instance);
            var wanted = new HashSet<Finding>(exceptions, ReferenceEqualityComparer.Instance);
            foreach (OccurrenceRef occurrence in _data.Occurrences)
            {
                if (wanted.Contains(occurrence.Finding))
                {
                    remaining.Add(occurrence.Finding);
                }
            }

            _exceptions = remaining.Count == 0 ? null : remaining;
        }
    }

    /// <summary>Takes the result of the preview for this value.</summary>
    /// <param name="text">What the first replaced place becomes; null when no place is replaced.</param>
    internal void SetPreview(string? text)
    {
        if (string.Equals(_computedPreview, text, StringComparison.Ordinal))
        {
            return;
        }

        _computedPreview = text;
        OnPropertyChanged(nameof(PreviewText));
        OnPropertyChanged(nameof(IsExamplePreview));
        OnPropertyChanged(nameof(PreviewToolTip));
    }

    /// <summary>Shows or hides the value and the text around it.</summary>
    /// <param name="isHidden">Whether values are hidden.</param>
    internal void SetHidden(bool isHidden)
    {
        if (_isHidden == isHidden)
        {
            return;
        }

        _isHidden = isHidden;
        OnPropertyChanged(nameof(DisplayValue));
        OnPropertyChanged(nameof(OtherSpellingsText));
        foreach (OccurrenceViewModel occurrence in Occurrences)
        {
            occurrence.SetHidden(isHidden);
        }
    }

    /// <summary>Loads the first page of places into the detail pane when none is loaded yet.</summary>
    internal void EnsureOccurrencesLoaded()
    {
        if (_loadedOccurrences == 0)
        {
            ShowMoreOccurrences();
        }
    }

    /// <summary>Loads the next page of places into the detail pane.</summary>
    [RelayCommand(CanExecute = nameof(HasMoreOccurrences))]
    internal void ShowMoreOccurrences()
    {
        int end = Math.Min(Count, _loadedOccurrences + PageSize);
        for (int i = _loadedOccurrences; i < end; i++)
        {
            OccurrenceRef occurrence = _data.Occurrences[i];
            Occurrences.Add(new OccurrenceViewModel(this, occurrence, _fileNames[occurrence.FileIndex], _isHidden));
        }

        _loadedOccurrences = end;
        OnPropertyChanged(nameof(OccurrenceRangeText));
        OnPropertyChanged(nameof(HasMoreOccurrences));
        ShowMoreOccurrencesCommand.NotifyCanExecuteChanged();
    }

    private void DecisionChanged()
    {
        NotifyDecision();
        Changed?.Invoke(this);
    }

    private void NotifyDecision()
    {
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(IsProcess));
        OnPropertyChanged(nameof(IsSkip));
        OnPropertyChanged(nameof(IsPartial));
        OnPropertyChanged(nameof(IsAllowlisted));
        OnPropertyChanged(nameof(ShowsResult));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(PreviewText));
        OnPropertyChanged(nameof(IsExamplePreview));
        OnPropertyChanged(nameof(PreviewToolTip));
        foreach (OccurrenceViewModel occurrence in Occurrences)
        {
            occurrence.RefreshSelection();
        }
    }

    private string Shown(string text) => _isHidden ? ValueMask.Mask(text.Length > MaxMaskedLength ? text[..MaxMaskedLength] : text) : text;

    private static string BuildWhereText(IReadOnlyList<string> places)
    {
        string listed = string.Join(Strings.Common_ListSeparator_Text, places.Take(ListedPlaces));
        return places.Count > ListedPlaces
            ? string.Format(CultureInfo.CurrentCulture, _whereMoreFormat, listed, places.Count - ListedPlaces)
            : listed;
    }

    // "8 sheet" for workbooks, "3 phần" for documents, "5 nơi" for both.
    private static string BuildPlaceSummary(ValueGroup data)
    {
        bool anySheet = false;
        bool anyPart = false;
        foreach (OccurrenceRef occurrence in data.Occurrences)
        {
            if (occurrence.Finding.Location is XlsxLocation)
            {
                anySheet = true;
            }
            else
            {
                anyPart = true;
            }

            if (anySheet && anyPart)
            {
                break;
            }
        }

        CompositeFormat format = anySheet && anyPart ? _mixedFormat : anySheet ? _sheetsFormat : _partsFormat;
        return string.Format(CultureInfo.CurrentCulture, format, data.Places.Count);
    }
}


