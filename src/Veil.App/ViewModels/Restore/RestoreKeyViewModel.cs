using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Veil.App.Resources;
using Veil.Core.Restoration;

namespace Veil.App.ViewModels.Restore;

/// <summary>
/// One recovery key of the list on the restore page: its title, whether it is open, how well it fits the chosen files and where
/// it came from. The values of an open key are held in memory only; nothing here is logged or part of a <c>ToString</c>.
/// </summary>
public sealed partial class RestoreKeyViewModel : ObservableObject
{
    // Parsed once: the strings come from resources, which do not change while the app runs.
    private static readonly CompositeFormat _titleFormat = CompositeFormat.Parse(Strings.Restore_Key_Title_Format);
    private static readonly CompositeFormat _codesFormat = CompositeFormat.Parse(Strings.Restore_Key_Codes_Format);
    private static readonly CompositeFormat _codesFilesFormat = CompositeFormat.Parse(Strings.Restore_Key_CodesFiles_Format);
    private static readonly CompositeFormat _matchFormat = CompositeFormat.Parse(Strings.Restore_Key_Match_Format);
    private static readonly CompositeFormat _sourceFormat = CompositeFormat.Parse(Strings.Restore_Key_Source_Format);
    private static readonly CompositeFormat _sourceMoreFormat = CompositeFormat.Parse(Strings.Restore_Key_SourceMore_Format);

    private const int MaxSourceNames = 3;

    internal RestoreKeyViewModel(RecoveryKeyInfo info, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(timeZone);

        Id = info.Id;
        CodeCount = info.CodeCount;
        CreatedAt = info.CreatedAt;
        Title = string.Format(
            CultureInfo.CurrentCulture,
            _titleFormat,
            TimeZoneInfo.ConvertTime(info.CreatedAt, timeZone).ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture));
    }

    /// <summary>Gets the id of the key.</summary>
    public Guid Id { get; }

    /// <summary>Gets how many codes the key holds.</summary>
    public int CodeCount { get; }

    /// <summary>Gets when the key was made.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Gets the title: <c>Lô 21/12/2026 14:32</c>.</summary>
    public string Title { get; }

    /// <summary>Gets whether the key can be used, needs its password, or cannot be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(IsLocked), nameof(IsOpening), nameof(IsUnreadable), nameof(DetailText), nameof(SourceText), nameof(HasSource), nameof(MatchText), nameof(HasMatch))]
    public partial RestoreKeyState State { get; private set; } = RestoreKeyState.Locked;

    /// <summary>Gets a value indicating whether the key is the one in use.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSource))]
    public partial bool IsSelected { get; internal set; }

    /// <summary>Gets a value indicating whether the key holds the most codes of the chosen files (the suggestion).</summary>
    [ObservableProperty]
    public partial bool IsBestMatch { get; internal set; }

    /// <summary>Gets the message of a key that cannot be read; empty otherwise.</summary>
    [ObservableProperty]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <summary>Gets how many of the codes found in the chosen files the key holds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MatchText), nameof(HasMatch))]
    public partial int MatchedCount { get; private set; }

    /// <summary>Gets how many different codes were found in the chosen files; 0 while no file is read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MatchText), nameof(HasMatch))]
    public partial int TotalCount { get; private set; }

    /// <summary>Gets a value indicating whether the key is open.</summary>
    public bool IsOpen => State == RestoreKeyState.Open;

    /// <summary>Gets a value indicating whether the key needs its password.</summary>
    public bool IsLocked => State == RestoreKeyState.Locked;

    /// <summary>Gets a value indicating whether the key is being opened.</summary>
    public bool IsOpening => State == RestoreKeyState.Opening;

    /// <summary>Gets a value indicating whether the key file cannot be read.</summary>
    public bool IsUnreadable => State == RestoreKeyState.Unreadable;

    /// <summary>Gets the line under the title: <c>2.958 mã · 5 file</c> (the files are known once the key is open).</summary>
    public string DetailText => Key is { } key
        ? string.Format(CultureInfo.CurrentCulture, _codesFilesFormat, FileSizeFormatter.FormatCount(CodeCount), FileSizeFormatter.FormatCount(key.SourceFileNames.Count))
        : string.Format(CultureInfo.CurrentCulture, _codesFormat, FileSizeFormatter.FormatCount(CodeCount));

    /// <summary>Gets the names of the files the key was made from; shown for the selected key only.</summary>
    public string SourceText
    {
        get
        {
            if (Key is not { SourceFileNames.Count: > 0 } key)
            {
                return string.Empty;
            }

            string names = string.Join(", ", key.SourceFileNames.Take(MaxSourceNames));
            return key.SourceFileNames.Count > MaxSourceNames
                ? string.Format(CultureInfo.CurrentCulture, _sourceMoreFormat, names, FileSizeFormatter.FormatCount(key.SourceFileNames.Count - MaxSourceNames))
                : string.Format(CultureInfo.CurrentCulture, _sourceFormat, names);
        }
    }

    /// <summary>Gets a value indicating whether the names of the source files are shown (the key is open and selected).</summary>
    public bool HasSource => IsOpen && IsSelected && SourceText.Length > 0;

    /// <summary>Gets <c>Chứa 2.931 trên 2.933 mã tìm thấy trong file</c>.</summary>
    public string MatchText => string.Format(
        CultureInfo.CurrentCulture,
        _matchFormat,
        FileSizeFormatter.FormatCount(MatchedCount),
        FileSizeFormatter.FormatCount(TotalCount));

    /// <summary>Gets a value indicating whether the match with the chosen files is known and shown.</summary>
    public bool HasMatch => IsOpen && TotalCount > 0;

    /// <summary>Gets the opened key; null while it is locked. Holds original values.</summary>
    internal RecoveryKey? Key { get; private set; }

    /// <summary>Gets the pseudonyms of the opened key; null while it is locked.</summary>
    internal PseudonymLookup? Lookup { get; private set; }

    internal void SetOpening() => State = RestoreKeyState.Opening;

    internal void SetLocked()
    {
        Key = null;
        Lookup = null;
        State = RestoreKeyState.Locked;
        OnPropertyChanged(nameof(DetailText));
    }

    internal void SetOpened(RecoveryKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        Key = key;
        Lookup = PseudonymLookup.From(key);
        ErrorText = string.Empty;
        State = RestoreKeyState.Open;
        OnPropertyChanged(nameof(DetailText));
        OnPropertyChanged(nameof(SourceText));
    }

    internal void SetUnreadable(string errorText)
    {
        Key = null;
        Lookup = null;
        ErrorText = errorText;
        State = RestoreKeyState.Unreadable;
        OnPropertyChanged(nameof(DetailText));
    }

    internal void SetMatch(int matched, int total)
    {
        MatchedCount = matched;
        TotalCount = total;
    }

    /// <inheritdoc />
    public override string ToString() => $"RestoreKeyViewModel {{ Id = {Id}, State = {State} }}";
}
