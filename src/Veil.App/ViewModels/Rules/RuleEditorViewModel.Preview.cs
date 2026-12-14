using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Veil.App.Resources;
using Veil.Core.Detection;
using Veil.Core.Model;

namespace Veil.App.ViewModels.Rules;

// The "try it" box: the rule is tried on a sample text a moment after the user stops typing.
public sealed partial class RuleEditorViewModel
{
    private static readonly TimeSpan _previewDebounce = TimeSpan.FromMilliseconds(300);

    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    // Cancelled and replaced on every change, so only the latest state can show a result.
    // Not disposed: a source nobody waits on holds no unmanaged resources, and a late Cancel() must not throw.
    private CancellationTokenSource? _previewCancellation;
    private Task _latestPreview = Task.CompletedTask;

    /// <summary>Gets or sets the sample text the rule is tried on.</summary>
    [ObservableProperty]
    public partial string PreviewText { get; set; } = string.Empty;

    /// <summary>Gets the sample text as runs, the parts the rule matches marked as hits.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PreviewPiece> PreviewPieces { get; private set; } = [];

    /// <summary>Gets a value indicating whether a regular expression ran out of time, so some matches may be missing.</summary>
    [ObservableProperty]
    public partial bool PreviewTimedOut { get; private set; }

    /// <summary>Gets a value indicating whether the box to try the rule is shown (rules on tables cannot be tried on plain text).</summary>
    public bool IsPreviewAvailable => SelectedType is CustomRuleType.Keyword or CustomRuleType.Pattern or CustomRuleType.Label;

    /// <summary>Gets the note that takes the place of the box for rules on tables, or an empty text.</summary>
    public string TableRuleNote => SelectedType switch
    {
        CustomRuleType.Column => TableNote(string.IsNullOrWhiteSpace(HeaderContains)
            ? null
            : string.Format(CultureInfo.CurrentCulture, _columnNoteFormat, HeaderContains.Trim())),
        CustomRuleType.RowCondition => TableNote(string.IsNullOrWhiteSpace(ColumnHeader) || string.IsNullOrWhiteSpace(ConditionValue)
            ? null
            : string.Format(CultureInfo.CurrentCulture, _rowNoteFormat, ColumnHeader.Trim(), ConditionValue.Trim())),
        _ => string.Empty,
    };

    /// <summary>Gets a task that completes when the latest preview has finished or was replaced by a newer one.</summary>
    internal Task WhenPreviewUpdatedAsync() => _latestPreview;

    partial void OnPreviewTextChanged(string value)
    {
        if (!_suppressPreviewEdit)
        {
            _previewEdited = true;
        }

        if (!_initializing)
        {
            SchedulePreview(textChanged: true);
        }
    }

    private static string TableNote(string? condition) =>
        condition is null ? Strings.Rules_Editor_TableNote_Text : $"{Strings.Rules_Editor_TableNote_Text} {condition}";

    private static string? DefaultPreviewText(CustomRuleType type) => type switch
    {
        CustomRuleType.Keyword => Strings.Rules_Editor_Preview_Keyword_Text,
        CustomRuleType.Pattern => Strings.Rules_Editor_Preview_Pattern_Text,
        CustomRuleType.Label => Strings.Rules_Editor_Preview_Label_Text,
        _ => null,
    };

    private static List<PreviewPiece> Plain(string text) => text.Length == 0 ? [] : [new PreviewPiece(text, IsHit: false)];

    // Puts a sample in the box without it counting as the user's own text.
    private void SetPreviewText(string text)
    {
        bool previous = _suppressPreviewEdit;
        _suppressPreviewEdit = true;
        try
        {
            PreviewText = text;
        }
        finally
        {
            _suppressPreviewEdit = previous;
        }
    }

    private void SchedulePreview(bool textChanged)
    {
        _previewCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _previewCancellation = cancellation;

        string text = PreviewText;
        if (textChanged)
        {
            // The offsets of the old result do not fit the new text.
            PreviewPieces = Plain(text);
            PreviewTimedOut = false;
        }

        if (!IsPreviewAvailable)
        {
            PreviewPieces = Plain(text);
            PreviewTimedOut = false;
            _latestPreview = Task.CompletedTask;
            return;
        }

        _latestPreview = RefreshPreviewAsync(BuildRule(), text, cancellation.Token);
    }

    private async Task RefreshPreviewAsync(Rule rule, string text, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_previewDebounce, _timeProvider, cancellationToken);

            // The regex runs off the UI thread; it has its own time limit.
            RulePreviewResult result = await Task.Run(() => RulePreview.Find(rule, text, cancellationToken), cancellationToken);

            // Only the latest state may show its result.
            cancellationToken.ThrowIfCancellationRequested();
            PreviewPieces = BuildPieces(text, result.Matches);
            PreviewTimedOut = result.TimedOut;
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer change or the dialog closed: nothing to show.
        }
        catch (Exception exception)
        {
            LogPreviewFailed(exception);
            PreviewPieces = Plain(text);
            PreviewTimedOut = false;
        }
    }

    private static List<PreviewPiece> BuildPieces(string text, IReadOnlyList<PreviewMatch> matches)
    {
        var pieces = new List<PreviewPiece>();
        int position = 0;
        foreach (PreviewMatch match in matches.OrderBy(match => match.Start))
        {
            // Matches do not overlap; the bounds check is a safety net.
            if (match.Length <= 0 || match.Start < position || match.Start + match.Length > text.Length)
            {
                continue;
            }

            if (match.Start > position)
            {
                pieces.Add(new PreviewPiece(text[position..match.Start], IsHit: false));
            }

            pieces.Add(new PreviewPiece(text.Substring(match.Start, match.Length), IsHit: true));
            position = match.Start + match.Length;
        }

        if (position < text.Length)
        {
            pieces.Add(new PreviewPiece(text[position..], IsHit: false));
        }

        return pieces;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Trying the rule on the sample text failed")]
    private partial void LogPreviewFailed(Exception exception);
}
