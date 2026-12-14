using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using Veil.App.Resources;

namespace Veil.App.ViewModels;

/// <summary>
/// A file that was cleaned recently, as the empty clean files page lists it: where the original is and when it was cleaned.
/// Adding it again puts the original on the list and scans it. Holds the path and a time, never any content.
/// </summary>
public sealed class RecentFileViewModel
{
    private static readonly CompositeFormat _todayFormat = CompositeFormat.Parse(Strings.CleanFiles_Recent_Today_Format);
    private static readonly CompositeFormat _yesterdayFormat = CompositeFormat.Parse(Strings.CleanFiles_Recent_Yesterday_Format);
    private static readonly CompositeFormat _dateFormat = CompositeFormat.Parse(Strings.CleanFiles_Recent_Date_Format);

    /// <summary>Initializes the entry.</summary>
    /// <param name="path">The full path of the original file.</param>
    /// <param name="cleanedAt">When the file was cleaned.</param>
    /// <param name="now">The time now, in the time zone of the user.</param>
    /// <param name="timeZone">The time zone of the user, which decides what "today" is.</param>
    /// <param name="reAdd">Adds the file again; takes this entry.</param>
    internal RecentFileViewModel(string path, DateTimeOffset cleanedAt, DateTimeOffset now, TimeZoneInfo timeZone, IAsyncRelayCommand<RecentFileViewModel?> reAdd)
    {
        Path = path;
        FileName = System.IO.Path.GetFileName(path);
        FolderPath = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
        string extension = System.IO.Path.GetExtension(path);
        FileKind = string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase) ? FileItemKind.Word : FileItemKind.Excel;
        WhenText = FormatWhen(cleanedAt, now, timeZone);
        ReAddCommand = new AsyncRelayCommand(() => reAdd.ExecuteAsync(this));
    }

    /// <summary>Gets the full path of the original file.</summary>
    public string Path { get; }

    /// <summary>Gets the name of the original file.</summary>
    public string FileName { get; }

    /// <summary>Gets the folder of the original file.</summary>
    public string FolderPath { get; }

    /// <summary>Gets the kind of document, which decides the icon.</summary>
    public FileItemKind FileKind { get; }

    /// <summary>Gets a value indicating whether the icon is the Word icon.</summary>
    public bool IsWord => FileKind == FileItemKind.Word;

    /// <summary>Gets a value indicating whether the icon is the Excel icon.</summary>
    public bool IsExcel => FileKind == FileItemKind.Excel;

    /// <summary>Gets when the file was cleaned: <c>Làm sạch hôm nay, 16:42</c>, <c>Làm sạch hôm qua, 16:42</c> or <c>Làm sạch ngày 08/12/2026</c>.</summary>
    public string WhenText { get; }

    /// <summary>Gets the command that adds the file to the list again and scans it.</summary>
    public IAsyncRelayCommand ReAddCommand { get; }

    /// <summary>Formats the time a file was cleaned relative to now.</summary>
    /// <param name="cleanedAt">When the file was cleaned.</param>
    /// <param name="now">The time now.</param>
    /// <param name="timeZone">The time zone of the user, which decides what "today" and "yesterday" are.</param>
    /// <returns>The text.</returns>
    internal static string FormatWhen(DateTimeOffset cleanedAt, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        DateTime cleaned = TimeZoneInfo.ConvertTime(cleanedAt, timeZone).DateTime;
        DateTime today = TimeZoneInfo.ConvertTime(now, timeZone).Date;
        if (cleaned.Date == today)
        {
            return string.Format(CultureInfo.InvariantCulture, _todayFormat, cleaned);
        }

        return cleaned.Date == today.AddDays(-1)
            ? string.Format(CultureInfo.InvariantCulture, _yesterdayFormat, cleaned)
            : string.Format(CultureInfo.InvariantCulture, _dateFormat, cleaned);
    }
}
