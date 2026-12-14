using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.ViewModels.Dialogs;
using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

/// <summary>
/// The form to add or change a custom rule (shown as a dialog). The result is the rule to store, or null when the user cancels.
/// Neither the sample text nor any keyword or pattern is ever logged.
/// </summary>
public sealed partial class RuleEditorViewModel : DialogContentViewModel<Rule?>, IDisposable
{
    private const double EditorMaxWidth = 720;
    private const int DefaultWordCount = 3;

    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _columnNoteFormat = CompositeFormat.Parse(Strings.Rules_Editor_TableNote_Column_Format);
    private static readonly CompositeFormat _rowNoteFormat = CompositeFormat.Parse(Strings.Rules_Editor_TableNote_Row_Format);

    private readonly string _id;
    private readonly bool _enabled;
    private readonly HashSet<string> _takenNames;

    // Only the value of the option is the source of truth: the list is rebuilt when the label changes and the combo box clears its selection then.
    private RedactionMethod _method = RedactionMethod.Pseudonym;

    // True from the first edit of the label box until the user clears it again: the label then no longer follows the name.
    private bool _labelEdited;
    private bool _suppressLabelEdit;
    private bool _previewEdited;
    private bool _suppressPreviewEdit;

    // Errors show under a field only after the user touched it (or tried to accept), so an empty new form is not red.
    private bool _nameTouched;
    private bool _fieldTouched;
    private bool _acceptAttempted;
    private bool _isValid;
    private bool _initializing = true;

    /// <summary>Initializes the form.</summary>
    /// <param name="existing">The rule to change, or null to add a new one.</param>
    /// <param name="existingNames">The names the rule must not take (the other custom rules of the profile).</param>
    /// <param name="timeProvider">The clock of the pause before the preview runs.</param>
    /// <param name="logger">Receives failures only, never rule content.</param>
    internal RuleEditorViewModel(Rule? existing, IEnumerable<string> existingNames, TimeProvider timeProvider, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(existingNames);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        if (existing is not null && CustomRuleTypeInfo.Of(existing) is null)
        {
            throw new ArgumentException("Only custom rules can be changed in this form.", nameof(existing));
        }

        _timeProvider = timeProvider;
        _logger = logger;
        _takenNames = new HashSet<string>(existingNames.Select(name => name.Trim()), StringComparer.OrdinalIgnoreCase);
        IsEditing = existing is not null;
        _id = existing?.Id ?? RuleIds.NewCustomId();
        _enabled = existing?.Enabled ?? true;

        TypeCards = [.. Enum.GetValues<CustomRuleType>().Select(type => new RuleTypeCardViewModel(type))];
        Title = IsEditing ? Strings.Rules_Editor_Edit_Title : Strings.Rules_Editor_Add_Title;
        PrimaryText = IsEditing ? Strings.Rules_Editor_Save_Button : Strings.Rules_Editor_Add_Button;
        CloseText = Strings.Rules_Dialog_Cancel_Button;

        Labels = [];
        Load(existing);
        UpdateTypeState();
        _initializing = false;

        Revalidate();
        PreviewPieces = Plain(PreviewText);
        SchedulePreview(textChanged: false);
    }

    /// <inheritdoc />
    public override string Title { get; }

    /// <inheritdoc />
    public override double MaxWidth => EditorMaxWidth;

    /// <summary>Gets the text of the primary button ("Thêm quy tắc" or "Lưu").</summary>
    public string PrimaryText { get; }

    /// <summary>Gets the text of the close button.</summary>
    public string CloseText { get; }

    /// <summary>Gets a value indicating whether an existing rule is changed (false when a new one is added).</summary>
    public bool IsEditing { get; }

    /// <summary>Gets the five cards that choose the kind of the rule.</summary>
    public IReadOnlyList<RuleTypeCardViewModel> TypeCards { get; }

    /// <summary>Gets or sets the kind of the rule; changing it keeps the name and the method.</summary>
    [ObservableProperty]
    public partial CustomRuleType SelectedType { get; set; }

    /// <summary>Gets a value indicating whether the keyword fields are shown.</summary>
    public bool IsKeyword => SelectedType == CustomRuleType.Keyword;

    /// <summary>Gets a value indicating whether the pattern fields are shown.</summary>
    public bool IsPattern => SelectedType == CustomRuleType.Pattern;

    /// <summary>Gets a value indicating whether the column field is shown.</summary>
    public bool IsColumn => SelectedType == CustomRuleType.Column;

    /// <summary>Gets a value indicating whether the row condition fields are shown.</summary>
    public bool IsRowCondition => SelectedType == CustomRuleType.RowCondition;

    /// <summary>Gets a value indicating whether the label fields are shown.</summary>
    public bool IsLabel => SelectedType == CustomRuleType.Label;

    /// <summary>Gets or sets the name of the rule.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>Gets the message under the name field, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNameError))]
    public partial string? NameError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="NameError"/> has text.</summary>
    public bool HasNameError => NameError is not null;

    /// <summary>Gets the message under the fields of the kind (what is missing or wrong), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFieldError))]
    public partial string? FieldError { get; private set; }

    /// <summary>Gets a value indicating whether <see cref="FieldError"/> has text.</summary>
    public bool HasFieldError => FieldError is not null;

    /// <summary>Gets or sets the keywords, one per line.</summary>
    [ObservableProperty]
    public partial string KeywordsText { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether letter case must match.</summary>
    [ObservableProperty]
    public partial bool CaseSensitive { get; set; }

    /// <summary>Gets or sets a value indicating whether only whole words match.</summary>
    [ObservableProperty]
    public partial bool WholeWord { get; set; } = true;

    /// <summary>Gets or sets the pattern (a mask where # is a digit and A a letter, or a regular expression).</summary>
    [ObservableProperty]
    public partial string PatternText { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the pattern is a regular expression.</summary>
    [ObservableProperty]
    public partial bool IsRegex { get; set; }

    /// <summary>Gets or sets the text the header of the column must contain.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TableRuleNote))]
    public partial string HeaderContains { get; set; } = string.Empty;

    /// <summary>Gets or sets the header of the column a row condition tests.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TableRuleNote))]
    public partial string ColumnHeader { get; set; } = string.Empty;

    /// <summary>Gets or sets the cell value that selects a row.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TableRuleNote))]
    public partial string ConditionValue { get; set; } = string.Empty;

    /// <summary>Gets the labels that introduce a value (at least one box is always there).</summary>
    public ObservableCollection<LabelItemViewModel> Labels { get; }

    /// <summary>Gets or sets where the value after a label ends.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLabelEndOfLine))]
    [NotifyPropertyChangedFor(nameof(IsLabelEndPunctuation))]
    [NotifyPropertyChangedFor(nameof(IsLabelEndWordCount))]
    public partial LabelValueEnd LabelEnd { get; set; } = LabelValueEnd.EndOfLine;

    /// <summary>Gets or sets a value indicating whether the value ends at the end of the line (choosing it sets <see cref="LabelEnd"/>).</summary>
    public bool IsLabelEndOfLine
    {
        get => LabelEnd == LabelValueEnd.EndOfLine;
        set => SetLabelEnd(value, LabelValueEnd.EndOfLine);
    }

    /// <summary>Gets or sets a value indicating whether the value ends at the next punctuation mark (choosing it sets <see cref="LabelEnd"/>).</summary>
    public bool IsLabelEndPunctuation
    {
        get => LabelEnd == LabelValueEnd.Punctuation;
        set => SetLabelEnd(value, LabelValueEnd.Punctuation);
    }

    /// <summary>Gets or sets a value indicating whether the value ends after some words (choosing it sets <see cref="LabelEnd"/>).</summary>
    public bool IsLabelEndWordCount
    {
        get => LabelEnd == LabelValueEnd.WordCount;
        set => SetLabelEnd(value, LabelValueEnd.WordCount);
    }

    /// <summary>Gets or sets the number of words of the value when it ends after some words.</summary>
    [ObservableProperty]
    public partial int WordCount { get; set; } = DefaultWordCount;

    /// <summary>Gets the six methods the user can choose from, each with an example that follows the label.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RedactionMethodOption> Methods { get; private set; } = [];

    /// <summary>Gets or sets the chosen method.</summary>
    [ObservableProperty]
    public partial RedactionMethodOption? SelectedMethod { get; set; }

    /// <summary>Gets the chosen method (it stays valid while the list is rebuilt).</summary>
    public RedactionMethod Method => _method;

    /// <summary>Gets a value indicating whether the label box is shown (only the label and pseudonym methods use a label).</summary>
    public bool IsLabelTextVisible => _method is RedactionMethod.Label or RedactionMethod.Pseudonym;

    /// <summary>
    /// Gets or sets the label of the replacement. It follows the name until the user types in it; clearing it makes it follow
    /// the name again.
    /// </summary>
    [ObservableProperty]
    public partial string LabelText { get; set; } = string.Empty;

    /// <inheritdoc />
    public override bool CanAccept => _isValid;

    /// <summary>Stops the preview; call it when the dialog is closed.</summary>
    public void Dispose()
    {
        _previewCancellation?.Cancel();
        _previewCancellation = null;
    }

    /// <inheritdoc />
    protected override Task AcceptAsync()
    {
        if (IsClosed)
        {
            return Task.CompletedTask;
        }

        if (!_isValid)
        {
            _acceptAttempted = true;
            Revalidate();
            return Task.CompletedTask;
        }

        Close(BuildRule());
        return Task.CompletedTask;
    }

    /// <summary>Builds the rule from the fields, as they are now (it may not be valid).</summary>
    /// <returns>The rule; for a change it keeps the id and the switch of the rule that was opened.</returns>
    internal Rule BuildRule()
    {
        string name = Name.Trim();
        var redaction = new RedactionOptions(_method, IsLabelTextVisible ? EffectiveLabel() : null);
        return SelectedType switch
        {
            CustomRuleType.Keyword => new KeywordRule(_id, name, _enabled, redaction, ParseKeywords(), CaseSensitive, WholeWord),
            CustomRuleType.Pattern => new PatternRule(_id, name, _enabled, redaction, PatternText, IsRegex),
            CustomRuleType.Column => new ColumnRule(_id, name, _enabled, redaction, HeaderContains.Trim()),
            CustomRuleType.RowCondition => new RowConditionRule(_id, name, _enabled, redaction, ColumnHeader.Trim(), ConditionValue.Trim()),
            _ => new LabelRule(_id, name, _enabled, redaction, ParseLabels(), LabelEnd, WordCount),
        };
    }

    [RelayCommand]
    private void SelectType(CustomRuleType type) => SelectedType = type;

    [RelayCommand]
    private void AddLabel() => Labels.Add(new LabelItemViewModel(string.Empty, OnFieldEdited));

    [RelayCommand]
    private void RemoveLabel(LabelItemViewModel? item)
    {
        if (item is null || !Labels.Remove(item))
        {
            return;
        }

        // One box stays so the user always has somewhere to type.
        if (Labels.Count == 0)
        {
            AddLabel();
        }

        OnFieldEdited();
    }

    partial void OnSelectedTypeChanged(CustomRuleType value)
    {
        if (_initializing)
        {
            return;
        }

        UpdateTypeState();

        // The fields of the new kind are untouched, so they show no error yet.
        _fieldTouched = false;
        Revalidate();
        SchedulePreview(textChanged: true);
    }

    partial void OnNameChanged(string value)
    {
        if (_initializing)
        {
            return;
        }

        _nameTouched = true;
        if (_labelEdited)
        {
            Revalidate();
            return;
        }

        SetLabelFromName();
        Revalidate();
    }

    partial void OnKeywordsTextChanged(string value) => OnFieldEdited();

    partial void OnCaseSensitiveChanged(bool value) => OnFieldEdited();

    partial void OnWholeWordChanged(bool value) => OnFieldEdited();

    partial void OnPatternTextChanged(string value) => OnFieldEdited();

    partial void OnIsRegexChanged(bool value) => OnFieldEdited();

    partial void OnHeaderContainsChanged(string value) => OnFieldEdited();

    partial void OnColumnHeaderChanged(string value) => OnFieldEdited();

    partial void OnConditionValueChanged(string value) => OnFieldEdited();

    partial void OnLabelEndChanged(LabelValueEnd value) => OnFieldEdited();

    partial void OnWordCountChanged(int value) => OnFieldEdited();

    partial void OnSelectedMethodChanged(RedactionMethodOption? value)
    {
        // A null selection happens when the list is replaced; it is not a choice of the user.
        if (value is null)
        {
            return;
        }

        _method = value.Method;
        OnPropertyChanged(nameof(IsLabelTextVisible));
        if (!_initializing)
        {
            Revalidate();
        }
    }

    partial void OnLabelTextChanged(string value)
    {
        if (_suppressLabelEdit || _initializing)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            // Cleared: the label follows the name again.
            _labelEdited = false;
            SetLabelFromName();
            return;
        }

        _labelEdited = true;
        RefreshMethods();
    }

    // One of the fields of the kind changed.
    private void OnFieldEdited()
    {
        if (_initializing)
        {
            return;
        }

        _fieldTouched = true;
        Revalidate();
        SchedulePreview(textChanged: false);
    }

    private void SetLabelEnd(bool selected, LabelValueEnd end)
    {
        // A radio button that is switched off by choosing another one reports false; only the chosen one counts.
        if (selected)
        {
            LabelEnd = end;
        }
    }

    private void SetLabelFromName()
    {
        _suppressLabelEdit = true;
        try
        {
            LabelText = RuleLabel.FromName(Name) ?? string.Empty;
        }
        finally
        {
            _suppressLabelEdit = false;
        }

        RefreshMethods();
    }

    private string? EffectiveLabel() =>
        !string.IsNullOrWhiteSpace(LabelText) ? LabelText.Trim() : RuleLabel.FromName(Name);

    private void RefreshMethods()
    {
        Methods = RedactionMethodTexts.Options(FindingKind.Custom, EffectiveLabel(), rowCondition: SelectedType == CustomRuleType.RowCondition);
        SelectedMethod = Methods.First(option => option.Method == _method);
    }

    // What follows from the kind: the cards, which fields show, the sample text, the methods and the note for table rules.
    private void UpdateTypeState()
    {
        foreach (RuleTypeCardViewModel card in TypeCards)
        {
            card.IsSelected = card.Type == SelectedType;
        }

        OnPropertyChanged(nameof(IsKeyword));
        OnPropertyChanged(nameof(IsPattern));
        OnPropertyChanged(nameof(IsColumn));
        OnPropertyChanged(nameof(IsRowCondition));
        OnPropertyChanged(nameof(IsLabel));
        OnPropertyChanged(nameof(IsPreviewAvailable));
        OnPropertyChanged(nameof(TableRuleNote));

        if (SelectedType == CustomRuleType.Label && Labels.Count == 0)
        {
            AddLabel();
        }

        if (!_previewEdited && DefaultPreviewText(SelectedType) is { } sample)
        {
            SetPreviewText(sample);
        }

        RefreshMethods();
    }

    private void Revalidate()
    {
        string? nameError = ValidateName();
        CustomRuleError fieldError = CustomRuleValidator.Validate(BuildRule());
        _isValid = nameError is null && fieldError == CustomRuleError.None;

        NameError = _nameTouched || _acceptAttempted ? nameError : null;
        FieldError = (_fieldTouched || _acceptAttempted) && fieldError != CustomRuleError.None ? RuleErrorText.For(fieldError) : null;
        NotifyCanAcceptChanged();
    }

    private string? ValidateName()
    {
        string name = Name.Trim();
        if (name.Length == 0)
        {
            return Strings.Rules_Editor_NameRequired_Text;
        }

        return _takenNames.Contains(name) ? Strings.Rules_Editor_NameTaken_Text : null;
    }

    // One keyword per line; blank lines and repeats are dropped (repeats ignore case unless the rule is case sensitive).
    private List<string> ParseKeywords()
    {
        var seen = new HashSet<string>(CaseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        var values = new List<string>();
        foreach (string line in KeywordsText.Split(['\r', '\n']))
        {
            string keyword = line.Trim();
            if (keyword.Length > 0 && seen.Add(keyword))
            {
                values.Add(keyword);
            }
        }

        return values;
    }

    private List<string> ParseLabels()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var labels = new List<string>();
        foreach (LabelItemViewModel item in Labels)
        {
            string label = item.Text.Trim();
            if (label.Length > 0 && seen.Add(label))
            {
                labels.Add(label);
            }
        }

        return labels;
    }

    // Fills the fields from the rule that is changed (a new rule keeps the defaults).
    private void Load(Rule? existing)
    {
        _suppressPreviewEdit = true;
        _suppressLabelEdit = true;
        try
        {
            SelectedType = existing is null ? CustomRuleType.Keyword : CustomRuleTypeInfo.Of(existing)!.Value;
            Name = existing?.Name ?? string.Empty;
            _method = existing?.Redaction.Method ?? RedactionMethod.Pseudonym;

            // A label that differs from what the name would give was typed by the user, so it is kept when the name changes.
            string? stored = existing?.Redaction.Label;
            string auto = RuleLabel.FromName(Name) ?? string.Empty;
            _labelEdited = !string.IsNullOrWhiteSpace(stored) && !string.Equals(stored.Trim(), auto, StringComparison.Ordinal);
            LabelText = _labelEdited ? stored!.Trim() : auto;

            switch (existing)
            {
                case KeywordRule keyword:
                    KeywordsText = string.Join('\n', keyword.Values);
                    CaseSensitive = keyword.CaseSensitive;
                    WholeWord = keyword.WholeWord;
                    break;
                case PatternRule pattern:
                    PatternText = pattern.Pattern;
                    IsRegex = pattern.IsRegex;
                    break;
                case ColumnRule column:
                    HeaderContains = column.HeaderContains;
                    break;
                case RowConditionRule row:
                    ColumnHeader = row.ColumnHeader;
                    ConditionValue = row.Value;
                    break;
                case LabelRule label:
                    foreach (string text in label.Labels)
                    {
                        Labels.Add(new LabelItemViewModel(text, OnFieldEdited));
                    }

                    LabelEnd = label.End;
                    WordCount = label.WordCount;
                    break;
                default:
                    break;
            }

            PreviewText = DefaultPreviewText(SelectedType) ?? string.Empty;
        }
        finally
        {
            _suppressPreviewEdit = false;
            _suppressLabelEdit = false;
        }
    }
}
