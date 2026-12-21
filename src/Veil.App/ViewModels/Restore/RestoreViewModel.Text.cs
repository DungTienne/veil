using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.App.ViewModels.Review;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

// The text mode (F19): the user pastes the answer of an AI and gets the original values back. Nothing is stored; the text and the
// restored text live in memory until the page is left or the text is cleared.
public sealed partial class RestoreViewModel
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _textRestoredFormat = CompositeFormat.Parse(Strings.Restore_Text_Restored_Format);
    private static readonly CompositeFormat _textPendingFormat = CompositeFormat.Parse(Strings.Restore_Text_Pending_Format);
    private static readonly CompositeFormat _textUnknownFormat = CompositeFormat.Parse(Strings.Restore_Text_Unknown_Format);
    private static readonly CompositeFormat _textTitleFormat = CompositeFormat.Parse(Strings.Restore_Text_ReviewTitle_Format);

    private TextRestorer? _textRestorer;
    private TextRestoreResult? _textResult;

    /// <summary>Gets or sets the answer of the AI that the user pasted. Never logged.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTextInput))]
    public partial string TextInput { get; set; } = string.Empty;

    /// <summary>Gets the bent codes of the text (they stay listed after they are accepted, so a click can be undone).</summary>
    public ObservableCollection<RestoreFuzzyItemViewModel> TextItems { get; } = [];

    /// <summary>Gets the restored text as runs: the text as it is, and the restored values (hidden behind bullets on request).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<OutputPiece> TextPieces { get; private set; } = [];

    /// <summary>Gets how many codes the restored text has replaced.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextRestoredText), nameof(HasTextOutput))]
    public partial int TextRestoredCount { get; private set; }

    /// <summary>Gets how many bent codes of the text are not accepted (waiting or skipped).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextPendingText), nameof(HasTextPending))]
    public partial int TextPendingCount { get; private set; }

    /// <summary>Gets how many codes of the right shape the key does not hold.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextUnknownText), nameof(HasTextUnknown))]
    public partial int TextUnknownCount { get; private set; }

    /// <summary>Gets a value indicating whether a text was pasted.</summary>
    public bool HasTextInput => TextInput.Length > 0;

    /// <summary>Gets a value indicating whether the restored text is shown (a text was pasted and a key is open).</summary>
    public bool HasTextOutput => _textResult is not null;

    /// <summary>Gets a value indicating whether the key in use is open, so a text can be restored.</summary>
    public bool HasOpenKey => SelectedKey is { IsOpen: true };

    /// <summary>Gets the hint of the empty output: paste a text, or open a key first.</summary>
    public string TextHintText => HasOpenKey ? Strings.Restore_Text_Empty_Text : Strings.Restore_Text_NeedKey_Text;

    /// <summary>Gets <c>Đã thay 3 mã</c>.</summary>
    public string TextRestoredText => string.Format(CultureInfo.CurrentCulture, _textRestoredFormat, FileSizeFormatter.FormatCount(TextRestoredCount));

    /// <summary>Gets <c>2 mã cần xem lại</c>.</summary>
    public string TextPendingText => string.Format(CultureInfo.CurrentCulture, _textPendingFormat, FileSizeFormatter.FormatCount(TextPendingCount));

    /// <summary>Gets <c>1 mã lạ, giữ nguyên</c>.</summary>
    public string TextUnknownText => string.Format(CultureInfo.CurrentCulture, _textUnknownFormat, FileSizeFormatter.FormatCount(TextUnknownCount));

    /// <summary>Gets a value indicating whether some bent codes are not accepted.</summary>
    public bool HasTextPending => TextPendingCount > 0;

    /// <summary>Gets a value indicating whether the text has codes the key does not hold.</summary>
    public bool HasTextUnknown => TextUnknownCount > 0;

    /// <summary>Gets a value indicating whether the text has bent codes to review.</summary>
    public bool HasTextItems => TextItems.Count > 0;

    /// <summary>Gets the title of the review list of the text: <c>2 mã viết lệch</c>.</summary>
    public string TextReviewTitleText => string.Format(CultureInfo.CurrentCulture, _textTitleFormat, FileSizeFormatter.FormatCount(TextItems.Count));

    /// <summary>Gets the counts of the decisions on the bent codes of the text.</summary>
    public string TextReviewCountsText
    {
        get
        {
            int accepted = TextItems.Count(static item => item.IsAccepted);
            int skipped = TextItems.Count(static item => item.IsSkipped);
            return string.Format(
                CultureInfo.CurrentCulture,
                _reviewCountsFormat,
                FileSizeFormatter.FormatCount(TextItems.Count - accepted - skipped),
                FileSizeFormatter.FormatCount(accepted),
                FileSizeFormatter.FormatCount(skipped));
        }
    }

    partial void OnTextInputChanged(string value) => RecomputeText();

    // A new key needs a new matcher; the text is restored again when there is one to restore.
    private void RebuildTextRestorer()
    {
        _textRestorer = null;
        OnPropertyChanged(nameof(HasOpenKey));
        OnPropertyChanged(nameof(TextHintText));
        if (TextInput.Length > 0)
        {
            RecomputeText();
        }
    }

    // Finds every code of the text; the bent ones are listed and not replaced until the user accepts them.
    private void RecomputeText()
    {
        TextItems.Clear();
        _textResult = null;
        if (TextInput.Length > 0 && SelectedKey is { IsOpen: true, Lookup: { } lookup })
        {
            _textRestorer ??= new TextRestorer(lookup);
            TextRestoreResult first = _textRestorer.Restore(TextInput, FuzzyAcceptance.None);
            foreach (PendingFuzzyMatch pending in first.Pending)
            {
                if (lookup.TryGetEntry(pending.Pseudonym, out RecoveryEntry? entry))
                {
                    TextItems.Add(new RestoreFuzzyItemViewModel(
                        pending.MatchedText,
                        pending.Pseudonym,
                        entry.Original,
                        pending.Context,
                        fileName: null,
                        locationText: null,
                        fileItemId: null,
                        pending.InputStart,
                        HideValues));
                }
            }

            _textResult = first;
        }

        ApplyTextResult();
    }

    // Restores the text again with the codes the user accepted so far.
    private void RefreshTextRestore()
    {
        if (_textRestorer is null || TextInput.Length == 0)
        {
            return;
        }

        _textResult = _textRestorer.Restore(TextInput, FuzzyAcceptance.Only(TextItems.Where(static item => item.IsAccepted).Select(static item => item.InputStart)));
        ApplyTextResult();
    }

    private void ApplyTextResult()
    {
        TextRestoredCount = _textResult is null ? 0 : _textResult.ExactCount + _textResult.AcceptedFuzzyCount;
        TextPendingCount = TextItems.Count(static item => !item.IsAccepted);
        TextUnknownCount = _textResult?.Unknown.Count ?? 0;
        RebuildTextPieces();
        OnPropertyChanged(nameof(HasTextOutput));
        OnPropertyChanged(nameof(HasTextItems));
        OnPropertyChanged(nameof(TextReviewTitleText));
        OnPropertyChanged(nameof(TextReviewCountsText));
        if (_textResult is not null)
        {
            LogTextRestored(TextRestoredCount, TextPendingCount, TextUnknownCount);
        }
    }

    // Draws the restored values as highlighted runs; hidden values are bullets of the same length, so the text keeps its shape.
    private void RebuildTextPieces()
    {
        if (_textResult is not { } result)
        {
            TextPieces = [];
            return;
        }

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
            pieces.Add(new OutputPiece(HideValues ? ValueMask.Mask(value) : value, IsReplacement: true));
            position = span.Start + span.Length;
        }

        if (position < text.Length)
        {
            pieces.Add(new OutputPiece(text[position..], IsReplacement: false));
        }

        TextPieces = pieces;
    }

    [RelayCommand]
    private async Task PasteTextAsync()
    {
        try
        {
            string? text = await _clipboard.GetTextAsync();
            if (!string.IsNullOrEmpty(text))
            {
                TextInput = text;
            }
        }
        catch (Exception exception)
        {
            LogClipboardFailed(exception);
            SetNotice(Strings.Restore_Text_PasteFailed_Text, isError: true);
        }
    }

    [RelayCommand]
    private void ClearText() => TextInput = string.Empty;

    [RelayCommand]
    private async Task CopyTextAsync()
    {
        if (_textResult is not { } result)
        {
            return;
        }

        try
        {
            await _clipboard.SetTextAsync(result.Text);
            SetNotice(Strings.Restore_Text_Copied_Text, isError: false);
        }
        catch (Exception exception)
        {
            LogClipboardFailed(exception);
            SetNotice(Strings.Restore_Text_CopyFailed_Text, isError: true);
        }
    }

    [RelayCommand]
    private void AcceptAllText()
    {
        foreach (RestoreFuzzyItemViewModel item in TextItems)
        {
            item.Decision = RestoreFuzzyDecision.Accepted;
        }

        RefreshTextRestore();
    }

    // Log messages carry counts only, never the text or a value.
    [LoggerMessage(Level = LogLevel.Debug, Message = "Restore text: {Restored} codes replaced, {Pending} bent codes left, {Unknown} unknown")]
    private partial void LogTextRestored(int restored, int pending, int unknown);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The clipboard failed while restoring a text")]
    private partial void LogClipboardFailed(Exception exception);
}
