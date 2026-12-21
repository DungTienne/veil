using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.Tests.ViewModels.Export;
using Veil.App.ViewModels.Restore;
using Veil.Core.Documents.Docx;
using Veil.Core.Documents.Xls;
using Veil.Core.Documents.Xlsx;
using Veil.Core.Profiles;
using Veil.Core.Restoration;
using Xunit;

namespace Veil.App.Tests.ViewModels.Restore;

/// <summary>
/// A restore page over a real key store and the real document handlers in a temp folder, with fakes for the pickers, the dialogs,
/// the clipboard, the shell and the secret store. Keys and "AI files" are fake data written by the test.
/// </summary>
internal sealed class RestoreHarness : IDisposable
{
    public const string Password = "mat-khau-demo-1";

    public static readonly DateTimeOffset OlderTime = new(2026, 12, 18, 9, 5, 0, TimeSpan.Zero);

    public static readonly DateTimeOffset NewerTime = new(2026, 12, 21, 14, 32, 0, TimeSpan.Zero);

    private RestoreHarness(string? savedPassword, AppSettings? settings)
    {
        Root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "veil-restore-" + Guid.NewGuid().ToString("N"))).FullName;
        AiFolder = Directory.CreateDirectory(Path.Combine(Root, "ai")).FullName;
        SettingsStore = new SettingsStore(Path.Combine(Root, "settings.json"));
        SettingsService = new SettingsService(SettingsStore, settings, NullLogger<SettingsService>.Instance, uiContext: null);
        Keys = new RecoveryKeyStore(Root);
        Secrets.Password = savedPassword;
        ViewModel = new RestoreViewModel(
            new RestoreService([new DocxHandler(), new XlsxHandler(), new XlsHandler()]),
            Keys,
            Secrets,
            SettingsService,
            Picker,
            Dialogs,
            Clipboard,
            Shell,
            Navigation,
            new ReportText(),
            Clock,
            NullLogger<RestoreViewModel>.Instance,
            uiContext: null);
    }

    public string Root { get; }

    /// <summary>Gets the folder of the files the "AI" returned.</summary>
    public string AiFolder { get; }

    public SettingsStore SettingsStore { get; }

    public SettingsService SettingsService { get; }

    public RecoveryKeyStore Keys { get; }

    public FakeSecretStore Secrets { get; } = new();

    public FakeFilePickerService Picker { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public FakeClipboardService Clipboard { get; } = new();

    public FakeShellService Shell { get; } = new();

    public FakeNavigationService Navigation { get; } = new();

    public FixedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 21, 15, 0, 0, TimeSpan.Zero));

    public RestoreViewModel ViewModel { get; }

    public static RestoreHarness Create(string? savedPassword = Password, AppSettings? settings = null) => new(savedPassword, settings);

    /// <summary>Saves a key with fake values. The key goes to the store the page reads, so call this before <see cref="InitializeAsync"/>.</summary>
    public async Task<RecoveryKey> SaveKeyAsync(DateTimeOffset createdAt, string password, params (string Pseudonym, string Original)[] entries)
    {
        var key = new RecoveryKey(
            Guid.NewGuid(),
            createdAt,
            ["khach-hang.xlsx", "hop-dong.docx"],
            entries.ToDictionary(static entry => entry.Pseudonym, static entry => new RecoveryEntry(entry.Original), StringComparer.Ordinal));
        RecoveryKeyOperationResult saved = await Keys.SaveAsync(key, password, TestContext.Current.CancellationToken);
        Assert.True(saved.IsSuccess);
        return key;
    }

    /// <summary>Starts the page and waits until the keys are listed and opened.</summary>
    public Task InitializeAsync() => ViewModel.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

    /// <summary>Writes a workbook with one text cell per text (column A of "Sheet1") in the folder of the AI files.</summary>
    public string WriteAiWorkbook(string name, params string[] texts)
    {
        string path = Path.Combine(AiFolder, name);
        MiniWorkbook.Create(path, ("Sheet1", texts));
        return path;
    }

    /// <summary>Reads all the text of a workbook (shared strings and sheets) as one string, to look for values in it.</summary>
    public static string ReadWorkbookText(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        var all = new StringBuilder();
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            all.AppendLine(reader.ReadToEnd());
        }

        return all.ToString();
    }

    public static string RestoredPath(string sourcePath) =>
        Path.Combine(Path.GetDirectoryName(sourcePath)!, Path.GetFileNameWithoutExtension(sourcePath) + "_restored" + Path.GetExtension(sourcePath));

    public void Dispose()
    {
        ViewModel.Dispose();
        SettingsService.Dispose();
        SettingsStore.Dispose();
        Keys.Dispose();
        Directory.Delete(Root, recursive: true);
    }
}
