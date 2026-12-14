using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>The "recent files" of the empty clean files page: what is listed, how it is shown, adding again and clearing.</summary>
public sealed class CleanFilesViewModelRecentTests : IDisposable
{
    private static readonly TimeSpan _failSafe = TimeSpan.FromSeconds(30);

    private readonly CleanFilesHarness _harness = new();

    private Veil.App.ViewModels.CleanFilesViewModel ViewModel => _harness.ViewModel;

    public void Dispose() => _harness.Dispose();

    // Saves the recent files the way the export does (the newest first) and starts the page.
    private async Task StartWithRecentAsync(params (string Path, DateTimeOffset At)[] entries)
    {
        AppSettings settings = AppSettings.Default with { MaxParallelFiles = 1 };
        foreach ((string path, DateTimeOffset at) in entries.Reverse())
        {
            settings = settings.WithRecentFiles([path], at);
        }

        await _harness.Settings.SaveAsync(settings, TestContext.Current.CancellationToken);
        await ViewModel.InitializeAsync();
        await ViewModel.WhenRecentLoadedAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Recent_ListsTheFilesThatStillExistNewestFirstAsync()
    {
        DateTimeOffset now = _harness.Clock.GetLocalNow();
        string first = _harness.CreateFile("first.docx");
        string third = _harness.CreateFile("third.xlsx");
        string missing = Path.Combine(_harness.FilesFolder, "gone.docx");

        await StartWithRecentAsync((first, now), (missing, now.AddHours(-1)), (third, now.AddDays(-3)));

        Assert.True(ViewModel.HasRecentFiles);
        Assert.Equal(["first.docx", "third.xlsx"], ViewModel.RecentFiles.Select(file => file.FileName));
        Assert.Equal([_harness.FilesFolder, _harness.FilesFolder], ViewModel.RecentFiles.Select(file => file.FolderPath));
        Assert.True(ViewModel.RecentFiles[0].IsWord);
        Assert.True(ViewModel.RecentFiles[1].IsExcel);
    }

    [Fact]
    public async Task Recent_ShowsWhenEachFileWasCleanedAsync()
    {
        DateTimeOffset now = _harness.Clock.GetLocalNow();
        string today = _harness.CreateFile("today.docx");
        string yesterday = _harness.CreateFile("yesterday.docx");
        string older = _harness.CreateFile("older.docx");

        await StartWithRecentAsync((today, now), (yesterday, now.AddDays(-1)), (older, now.AddDays(-5)));

        DateTime olderLocal = TimeZoneInfo.ConvertTime(now.AddDays(-5), _harness.Clock.LocalTimeZone).DateTime;
        Assert.Equal($"Làm sạch hôm nay, {now:HH:mm}", ViewModel.RecentFiles[0].WhenText);
        Assert.Equal($"Làm sạch hôm qua, {now.AddDays(-1):HH:mm}", ViewModel.RecentFiles[1].WhenText);
        Assert.Equal($"Làm sạch ngày {olderLocal:dd/MM/yyyy}", ViewModel.RecentFiles[2].WhenText);
    }

    [Fact]
    public async Task Recent_NothingSaved_IsEmptyAsync()
    {
        await _harness.StartAsync();
        await ViewModel.WhenRecentLoadedAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.False(ViewModel.HasRecentFiles);
        Assert.Empty(ViewModel.RecentFiles);
        Assert.False(ViewModel.ClearRecentCommand.CanExecute(null));
    }

    [Fact]
    public async Task ReAdd_PutsTheFileOnTheListAndScansItAtOnceAsync()
    {
        string path = _harness.CreateFile("again.docx");
        _harness.Handler.SetContent("again.docx", phones: 2, emails: 0);
        await StartWithRecentAsync((path, _harness.Clock.GetLocalNow()));

        await ViewModel.RecentFiles[0].ReAddCommand.ExecuteAsync(null);
        await _harness.WaitForScanAsync();

        Veil.App.ViewModels.FileItemViewModel item = Assert.Single(ViewModel.Files);
        Assert.Equal(path, item.Path);
        Assert.True(ViewModel.IsFinished);
        Assert.Equal("2", ViewModel.PhoneCountText);
        Assert.False(ViewModel.IsEmpty);
    }

    [Fact]
    public async Task ReAdd_TheCommandOfThePageDoesTheSameAsync()
    {
        string path = _harness.CreateFile("again.docx");
        await StartWithRecentAsync((path, _harness.Clock.GetLocalNow()));

        await ViewModel.ReAddRecentCommand.ExecuteAsync(ViewModel.RecentFiles[0]);
        await _harness.WaitForScanAsync();

        Assert.Equal(["again.docx"], ViewModel.Files.Select(file => file.FileName));
    }

    [Fact]
    public async Task ReAdd_FileThatIsGoneByNow_LeavesTheListInsteadAsync()
    {
        string path = _harness.CreateFile("again.docx");
        string other = _harness.CreateFile("other.docx");
        await StartWithRecentAsync((path, _harness.Clock.GetLocalNow()), (other, _harness.Clock.GetLocalNow().AddHours(-1)));
        File.Delete(path);

        await ViewModel.RecentFiles[0].ReAddCommand.ExecuteAsync(null);

        Assert.Empty(ViewModel.Files);
        Assert.Equal(["other.docx"], ViewModel.RecentFiles.Select(file => file.FileName));
        Assert.True(ViewModel.HasRecentFiles);
    }

    [Fact]
    public async Task ClearRecent_EmptiesTheListAndTheSavedHistoryAsync()
    {
        string path = _harness.CreateFile("a.docx");
        await StartWithRecentAsync((path, _harness.Clock.GetLocalNow()));
        Assert.True(ViewModel.ClearRecentCommand.CanExecute(null));

        await ViewModel.ClearRecentCommand.ExecuteAsync(null);

        Assert.Empty(ViewModel.RecentFiles);
        Assert.False(ViewModel.HasRecentFiles);
        Assert.False(ViewModel.ClearRecentCommand.CanExecute(null));
        Assert.Empty((await _harness.Settings.LoadAsync(TestContext.Current.CancellationToken)).RecentFiles);
    }

    [Fact]
    public async Task Recent_AreReadAgainWhenTheListBecomesEmptyAgainAsync()
    {
        string first = _harness.CreateFile("first.docx");
        string second = _harness.CreateFile("second.docx");
        await StartWithRecentAsync((first, _harness.Clock.GetLocalNow()));
        await _harness.AddAndScanAsync("first.docx");

        // Another clean (for example the export of an earlier page) changed the history meanwhile.
        await _harness.Settings.UpdateAsync(settings => settings.WithRecentFiles([second], _harness.Clock.GetUtcNow()), TestContext.Current.CancellationToken);
        ViewModel.ClearListCommand.Execute(null);
        await ViewModel.WhenRecentLoadedAsync().WaitAsync(_failSafe, TestContext.Current.CancellationToken);

        Assert.Equal(["second.docx", "first.docx"], ViewModel.RecentFiles.Select(file => file.FileName));
    }

    [Theory]
    [InlineData("2026-12-14T16:42:00+00:00", "2026-12-14T20:00:00+00:00", "Làm sạch hôm nay, 16:42")]
    [InlineData("2026-12-13T23:59:00+00:00", "2026-12-14T00:01:00+00:00", "Làm sạch hôm qua, 23:59")]
    [InlineData("2026-12-08T09:05:00+00:00", "2026-12-14T08:00:00+00:00", "Làm sạch ngày 08/12/2026")]
    [InlineData("2025-12-14T09:05:00+00:00", "2026-12-14T08:00:00+00:00", "Làm sạch ngày 14/12/2025")]
    public void FormatWhen_ComparesTheDaysInTheTimeZoneOfTheUser(string cleaned, string now, string expected) =>
        Assert.Equal(
            expected,
            Veil.App.ViewModels.RecentFileViewModel.FormatWhen(DateTimeOffset.Parse(cleaned, System.Globalization.CultureInfo.InvariantCulture), DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), TimeZoneInfo.Utc));

    [Fact]
    public void FormatWhen_UsesTheLocalDayNotTheUtcDay()
    {
        TimeZoneInfo plus7 = TimeZoneInfo.CreateCustomTimeZone("test+7", TimeSpan.FromHours(7), "test", "test");

        // 20:00 UTC is 03:00 the next day at +7: the same day as "now" (10:00 +7), though the UTC dates differ.
        string text = Veil.App.ViewModels.RecentFileViewModel.FormatWhen(
            new DateTimeOffset(2026, 12, 13, 20, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 14, 3, 0, 0, TimeSpan.Zero),
            plus7);

        Assert.Equal("Làm sạch hôm nay, 03:00", text);
    }
}
