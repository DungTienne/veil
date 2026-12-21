using Microsoft.Extensions.Logging.Abstractions;
using Veil.App.Services;
using Veil.App.Tests.ViewModels.CleanFiles;
using Veil.App.Tests.ViewModels.Export;
using Veil.App.ViewModels.Dialogs;
using Veil.App.ViewModels.Export;
using Veil.App.ViewModels.Settings;
using Veil.Core.Metadata;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.Settings;

/// <summary>The settings page: what it shows, what it saves at once, and how it follows the settings of the whole app.</summary>
public sealed class SettingsViewModelTests : IDisposable
{
    private SettingsHarness? _harness;

    public void Dispose() => _harness?.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SettingsHarness Create(AppSettings? initial = null, bool blockedStore = false, int cpuCount = 8, TimeSpan? saveDelay = null, string? version = "0.1.0+abc123")
    {
        _harness = SettingsHarness.Create(initial, blockedStore, cpuCount, saveDelay, version);
        return _harness;
    }

    [Fact]
    public void New_ShowsTheSettingsInUse()
    {
        var settings = AppSettings.Default with
        {
            Theme = ThemePreference.Dark,
            MaxParallelFiles = 6,
            OutputFolder = OutputFolderMode.BesideSource,
            FileNameSuffix = "_sach",
            VerifyAfterExport = false,
            HideValuesInReview = true,
            Metadata = MetadataOptions.Default with { Enabled = false },
        };

        SettingsViewModel page = Create(settings).ViewModel;

        Assert.Equal(ThemePreference.Dark, page.SelectedTheme.Value);
        Assert.Equal(6, page.ParallelFiles);
        Assert.False(page.IsParallelAuto);
        Assert.Equal(OutputFolderMode.BesideSource, page.SelectedFolderChoice.Mode);
        Assert.False(page.IsCustomFolder);
        Assert.Equal("_sach", page.FileNameSuffix);
        Assert.False(page.VerifyAfterExport);
        Assert.False(page.RemoveMetadataByDefault);
        Assert.True(page.HideValuesInReview);
        Assert.False(page.HasError);
        Assert.False(page.HasSuffixError);
        Assert.Equal(0, _harness!.Counting.UpdateCalls);
    }

    [Fact]
    public void Choices_HaveTheLabelAsText()
    {
        SettingsViewModel page = Create().ViewModel;

        Assert.Equal(["Theo hệ thống", "Sáng", "Tối"], page.ThemeChoices.Select(choice => choice.ToString()));
        Assert.Equal(["Thư mục con Veil_cleaned cạnh file gốc", "Cạnh file gốc", "Thư mục khác…"], page.FolderChoices.Select(choice => choice.ToString()));
    }

    [Theory]
    [InlineData(ThemePreference.Dark)]
    [InlineData(ThemePreference.Light)]
    public async Task Theme_Choosing_IsSavedAtOnceAsync(ThemePreference theme)
    {
        SettingsHarness harness = Create();

        harness.ViewModel.SelectedTheme = ThemeChoice.For(theme);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(theme, harness.Service.Current.Theme);
        Assert.Equal(theme, (await harness.LoadSavedAsync()).Theme);
    }

    [Fact]
    public async Task Toggles_AreSavedAtOnceAsync()
    {
        SettingsHarness harness = Create();
        SettingsViewModel page = harness.ViewModel;

        page.VerifyAfterExport = false;
        page.HideValuesInReview = true;
        page.RemoveMetadataByDefault = false;
        await page.WhenIdleAsync();
        AppSettings saved = await harness.LoadSavedAsync();

        Assert.False(saved.VerifyAfterExport);
        Assert.True(saved.HideValuesInReview);
        Assert.False(saved.Metadata.Enabled);
    }

    [Fact]
    public async Task RemoveMetadata_ChangesTheMainSwitchOnly_KeepsTheItemsAsync()
    {
        var metadata = new MetadataOptions(Enabled: true, Authors: false, CompanyManager: true, Comments: false, CustomProperties: true, UnhideSheets: false);
        SettingsHarness harness = Create(AppSettings.Default with { Metadata = metadata });

        harness.ViewModel.RemoveMetadataByDefault = false;
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(metadata with { Enabled = false }, (await harness.LoadSavedAsync()).Metadata);
    }

    [Fact]
    public async Task Parallel_Auto_ShowsTheNumberTheAppChoosesAsync()
    {
        SettingsViewModel page = Create(cpuCount: 8).ViewModel;

        Assert.True(page.IsParallelAuto);
        Assert.False(page.IsParallelFixed);
        Assert.Equal(4, page.ParallelFiles);
        Assert.Equal(8, page.CpuCount);
        Assert.Contains("8 nhân CPU", page.ParallelCaptionText);
        Assert.Contains("Tự động: 4", page.ParallelCaptionText);
        Assert.False(page.UseAutoParallelCommand.CanExecute(null));
        await page.WhenIdleAsync();
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(8, 4)]
    public void Parallel_Auto_FollowsTheNumberOfProcessors(int cpuCount, int expected)
    {
        SettingsViewModel page = Create(cpuCount: cpuCount).ViewModel;

        Assert.Equal(expected, page.ParallelFiles);
    }

    [Fact]
    public async Task Parallel_IncreaseFromAuto_StartsFromTheShownNumber_AndStoresAFixedValueAsync()
    {
        SettingsHarness harness = Create(cpuCount: 3);
        SettingsViewModel page = harness.ViewModel;

        page.IncreaseParallelCommand.Execute(null);
        await page.WhenIdleAsync();

        Assert.Equal(3, page.ParallelFiles);
        Assert.False(page.IsParallelAuto);
        Assert.True(page.IsParallelFixed);
        Assert.Equal(3, (await harness.LoadSavedAsync()).MaxParallelFiles);
        Assert.DoesNotContain("Tự động", page.ParallelCaptionText);
        Assert.True(page.UseAutoParallelCommand.CanExecute(null));
    }

    [Fact]
    public async Task Parallel_DecreaseFromAuto_StartsFromTheShownNumberAsync()
    {
        SettingsHarness harness = Create(cpuCount: 8);

        harness.ViewModel.DecreaseParallelCommand.Execute(null);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(3, harness.ViewModel.ParallelFiles);
        Assert.Equal(3, (await harness.LoadSavedAsync()).MaxParallelFiles);
    }

    [Fact]
    public async Task Parallel_StopsAtTheLimitsAsync()
    {
        SettingsHarness harness = Create(AppSettings.Default with { MaxParallelFiles = 15 });
        SettingsViewModel page = harness.ViewModel;

        page.IncreaseParallelCommand.Execute(null);
        Assert.Equal(16, page.ParallelFiles);
        Assert.False(page.IncreaseParallelCommand.CanExecute(null));
        Assert.True(page.DecreaseParallelCommand.CanExecute(null));

        while (page.DecreaseParallelCommand.CanExecute(null))
        {
            page.DecreaseParallelCommand.Execute(null);
        }

        await page.WhenIdleAsync();

        Assert.Equal(1, page.ParallelFiles);
        Assert.False(page.DecreaseParallelCommand.CanExecute(null));
        Assert.True(page.IncreaseParallelCommand.CanExecute(null));
        Assert.Equal(1, (await harness.LoadSavedAsync()).MaxParallelFiles);
    }

    [Fact]
    public async Task Parallel_UseAuto_GoesBackToNullAsync()
    {
        SettingsHarness harness = Create(AppSettings.Default with { MaxParallelFiles = 10 }, cpuCount: 8);
        SettingsViewModel page = harness.ViewModel;
        Assert.Equal(10, page.ParallelFiles);

        page.UseAutoParallelCommand.Execute(null);
        await page.WhenIdleAsync();

        Assert.True(page.IsParallelAuto);
        Assert.Equal(4, page.ParallelFiles);
        Assert.Null(harness.Service.Current.MaxParallelFiles);
        Assert.Null((await harness.LoadSavedAsync()).MaxParallelFiles);
    }

    [Fact]
    public async Task Parallel_AutoThenFixedThenAuto_EndsWithNullAsync()
    {
        SettingsHarness harness = Create(cpuCount: 8);
        SettingsViewModel page = harness.ViewModel;

        page.IncreaseParallelCommand.Execute(null);
        page.IncreaseParallelCommand.Execute(null);
        await page.WhenIdleAsync();
        Assert.Equal(6, harness.Service.Current.MaxParallelFiles);

        page.UseAutoParallelCommand.Execute(null);
        await page.WhenIdleAsync();

        Assert.Null(harness.Service.Current.MaxParallelFiles);
    }

    [Fact]
    public async Task Folder_NonCustomChoice_IsSavedAsync()
    {
        SettingsHarness harness = Create();

        harness.ViewModel.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.BesideSource);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(OutputFolderMode.BesideSource, (await harness.LoadSavedAsync()).OutputFolder);
        Assert.Empty(harness.Picker.FolderTitles);
        Assert.Contains("cùng thư mục", harness.ViewModel.FolderCaptionText);
    }

    [Fact]
    public async Task Folder_Custom_AsksForAFolder_AndSavesItAsync()
    {
        SettingsHarness harness = Create();
        harness.Picker.Folder = @"D:\Ket qua";

        harness.ViewModel.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.Custom);
        await harness.ViewModel.WhenIdleAsync();
        AppSettings saved = await harness.LoadSavedAsync();

        Assert.Single(harness.Picker.FolderTitles);
        Assert.Equal(OutputFolderMode.Custom, saved.OutputFolder);
        Assert.Equal(@"D:\Ket qua", saved.CustomOutputFolder);
        Assert.True(harness.ViewModel.IsCustomFolder);
        Assert.Equal(@"D:\Ket qua", harness.ViewModel.CustomOutputFolder);
        Assert.Equal(@"D:\Ket qua", harness.ViewModel.FolderCaptionText);
    }

    [Fact]
    public async Task Folder_Custom_Cancelled_GoesBackToThePreviousChoice_AndSavesNothingAsync()
    {
        SettingsHarness harness = Create(AppSettings.Default with { OutputFolder = OutputFolderMode.BesideSource });
        harness.Picker.Folder = null;

        harness.ViewModel.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.Custom);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(OutputFolderMode.BesideSource, harness.ViewModel.SelectedFolderChoice.Mode);
        Assert.False(harness.ViewModel.IsCustomFolder);
        Assert.Equal(0, harness.Counting.UpdateCalls);
        Assert.False(File.Exists(Path.Combine(harness.Root, "settings.json")));
    }

    [Fact]
    public async Task Folder_ChangeCommand_PicksAnotherFolderAsync()
    {
        SettingsHarness harness = Create(AppSettings.Default with { OutputFolder = OutputFolderMode.Custom, CustomOutputFolder = @"D:\Cu" });
        harness.Picker.Folder = @"E:\Moi";

        await harness.ViewModel.ChangeCustomFolderCommand.ExecuteAsync(null);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(@"E:\Moi", (await harness.LoadSavedAsync()).CustomOutputFolder);
        Assert.Equal(@"E:\Moi", harness.ViewModel.CustomOutputFolder);
    }

    [Fact]
    public async Task Folder_ChangeCommand_Cancelled_KeepsTheOldFolderAsync()
    {
        SettingsHarness harness = Create(AppSettings.Default with { OutputFolder = OutputFolderMode.Custom, CustomOutputFolder = @"D:\Cu" });

        await harness.ViewModel.ChangeCustomFolderCommand.ExecuteAsync(null);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(OutputFolderMode.Custom, harness.ViewModel.SelectedFolderChoice.Mode);
        Assert.Equal(@"D:\Cu", harness.ViewModel.CustomOutputFolder);
        Assert.Equal(0, harness.Counting.UpdateCalls);
    }

    [Fact]
    public async Task Folder_PickerFails_GoesBackAsync()
    {
        SettingsHarness harness = Create();
        harness.Picker.Failure = new InvalidOperationException("no picker");

        harness.ViewModel.SelectedFolderChoice = OutputFolderChoice.For(OutputFolderMode.Custom);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal(OutputFolderMode.SubfolderBesideSource, harness.ViewModel.SelectedFolderChoice.Mode);
        Assert.Equal(0, harness.Counting.UpdateCalls);
    }

    [Fact]
    public async Task Suffix_Valid_IsSavedWhenTheTypingStops_NotOnEveryKeyAsync()
    {
        SettingsHarness harness = Create();
        SettingsViewModel page = harness.ViewModel;

        page.FileNameSuffix = "_s";
        page.FileNameSuffix = "_sa";
        page.FileNameSuffix = "_sach";
        harness.Clock.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(0, harness.Counting.UpdateCalls);

        harness.Clock.Advance(TimeSpan.FromMilliseconds(200));
        await page.WhenIdleAsync();

        Assert.Equal(1, harness.Counting.UpdateCalls);
        Assert.Equal("_sach", (await harness.LoadSavedAsync()).FileNameSuffix);
        Assert.False(page.HasSuffixError);
        Assert.Equal("bao_cao.xlsx → bao_cao_sach.xlsx", page.ExampleText);
    }

    [Theory]
    [InlineData("", "không được để trống")]
    [InlineData("   ", "không được để trống")]
    [InlineData("_a/b", "không được chứa ký tự")]
    [InlineData("a:b", "không được chứa ký tự")]
    public async Task Suffix_Invalid_ShowsAnError_AndIsNotSavedAsync(string text, string expectedPart)
    {
        SettingsHarness harness = Create();
        SettingsViewModel page = harness.ViewModel;

        page.FileNameSuffix = text;
        harness.Clock.Advance(TimeSpan.FromSeconds(5));
        await page.WhenIdleAsync();

        Assert.True(page.HasSuffixError);
        Assert.Contains(expectedPart, page.SuffixError);
        Assert.Equal(0, harness.Counting.UpdateCalls);
        Assert.Equal("bao_cao.xlsx → bao_cao_cleaned.xlsx", page.ExampleText);
    }

    [Fact]
    public async Task Suffix_ValidTextThenInvalid_DropsThePendingSaveAsync()
    {
        SettingsHarness harness = Create();
        SettingsViewModel page = harness.ViewModel;

        page.FileNameSuffix = "_ok";
        page.FileNameSuffix = "_bad?";
        harness.Clock.Advance(TimeSpan.FromSeconds(5));
        await page.WhenIdleAsync();

        Assert.Equal(0, harness.Counting.UpdateCalls);
        Assert.True(page.HasSuffixError);
    }

    [Fact]
    public async Task Suffix_FixedAfterAnError_ClearsItAndSavesAsync()
    {
        SettingsHarness harness = Create();
        SettingsViewModel page = harness.ViewModel;
        page.FileNameSuffix = "";

        page.FileNameSuffix = "_moi";
        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        await page.WhenIdleAsync();

        Assert.False(page.HasSuffixError);
        Assert.Equal("_moi", (await harness.LoadSavedAsync()).FileNameSuffix);
    }

    [Fact]
    public async Task Suffix_PendingWhenThePageIsDisposed_IsSavedAtOnceAsync()
    {
        SettingsHarness harness = Create();
        harness.ViewModel.FileNameSuffix = "_het";

        harness.ViewModel.Dispose();
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal("_het", (await harness.LoadSavedAsync()).FileNameSuffix);
    }

    [Fact]
    public async Task RestoreDefaults_Confirmed_ResetsExceptTheProfileAndTheRecentFilesAsync()
    {
        AppSettings changed = AppSettings.Default with
        {
            Theme = ThemePreference.Dark,
            MaxParallelFiles = 9,
            OutputFolder = OutputFolderMode.Custom,
            CustomOutputFolder = @"D:\Ket qua",
            FileNameSuffix = "_x",
            VerifyAfterExport = false,
            HideValuesInReview = true,
            Metadata = MetadataOptions.Default with { Enabled = false, Authors = false },
            LastProfileName = "Hợp đồng",
        };
        changed = changed.WithRecentFiles([@"D:\a.docx"], new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        SettingsHarness harness = Create(changed);
        harness.Dialogs.Answer = true;

        await harness.ViewModel.RestoreDefaultsCommand.ExecuteAsync(null);
        await harness.ViewModel.WhenIdleAsync();
        AppSettings saved = await harness.LoadSavedAsync();

        Assert.Single(harness.Dialogs.Questions);
        Assert.Equal(AppSettings.Default with { LastProfileName = "Hợp đồng", RecentFiles = changed.RecentFiles }, harness.Service.Current);
        Assert.Equal("Hợp đồng", saved.LastProfileName);
        Assert.Equal(@"D:\a.docx", Assert.Single(saved.RecentFiles).Path);
        Assert.Equal(ThemePreference.System, saved.Theme);
        Assert.Equal(AppSettings.DefaultFileNameSuffix, saved.FileNameSuffix);

        // The page shows the defaults.
        SettingsViewModel page = harness.ViewModel;
        Assert.Equal(ThemePreference.System, page.SelectedTheme.Value);
        Assert.True(page.IsParallelAuto);
        Assert.Equal(OutputFolderMode.SubfolderBesideSource, page.SelectedFolderChoice.Mode);
        Assert.Equal("_cleaned", page.FileNameSuffix);
        Assert.True(page.VerifyAfterExport);
        Assert.True(page.RemoveMetadataByDefault);
        Assert.False(page.HideValuesInReview);
    }

    [Fact]
    public async Task RestoreDefaults_Declined_ChangesNothingAsync()
    {
        SettingsHarness harness = Create(AppSettings.Default with { Theme = ThemePreference.Dark });
        harness.Dialogs.Answer = false;

        await harness.ViewModel.RestoreDefaultsCommand.ExecuteAsync(null);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Single(harness.Dialogs.Questions);
        Assert.Equal(0, harness.Counting.UpdateCalls);
        Assert.Equal(ThemePreference.Dark, harness.Service.Current.Theme);
        Assert.Equal(ThemePreference.Dark, harness.ViewModel.SelectedTheme.Value);
    }

    [Fact]
    public async Task RestoreDefaults_WithAnUnusableSuffixTyped_ShowsTheDefaultSuffixAgainAsync()
    {
        SettingsHarness harness = Create();
        harness.ViewModel.FileNameSuffix = "";
        Assert.True(harness.ViewModel.HasSuffixError);

        await harness.ViewModel.RestoreDefaultsCommand.ExecuteAsync(null);
        await harness.ViewModel.WhenIdleAsync();

        Assert.Equal("_cleaned", harness.ViewModel.FileNameSuffix);
        Assert.False(harness.ViewModel.HasSuffixError);
    }

    [Fact]
    public async Task Changed_FromAnotherScreen_UpdatesThePage_WithoutSavingAsync()
    {
        SettingsHarness harness = Create();

        await harness.Service.UpdateAsync(
            settings => settings with
            {
                Theme = ThemePreference.Light,
                MaxParallelFiles = 7,
                OutputFolder = OutputFolderMode.BesideSource,
                FileNameSuffix = "_tu_man_xuat",
                VerifyAfterExport = false,
                HideValuesInReview = true,
                Metadata = settings.Metadata with { Enabled = false },
            },
            Token);
        SettingsViewModel page = harness.ViewModel;

        Assert.Equal(ThemePreference.Light, page.SelectedTheme.Value);
        Assert.Equal(7, page.ParallelFiles);
        Assert.False(page.IsParallelAuto);
        Assert.Equal(OutputFolderMode.BesideSource, page.SelectedFolderChoice.Mode);
        Assert.Equal("_tu_man_xuat", page.FileNameSuffix);
        Assert.False(page.VerifyAfterExport);
        Assert.True(page.HideValuesInReview);
        Assert.False(page.RemoveMetadataByDefault);
        Assert.Equal(0, harness.Counting.UpdateCalls);
        Assert.Empty(harness.Picker.FolderTitles);
    }

    [Fact]
    public async Task Changed_WhileTheUserTypesTheSuffix_KeepsTheTextAsync()
    {
        SettingsHarness harness = Create();
        SettingsViewModel page = harness.ViewModel;
        page.FileNameSuffix = "_dang_go";

        await harness.Service.UpdateAsync(settings => settings with { HideValuesInReview = true }, Token);

        Assert.True(page.HideValuesInReview);
        Assert.Equal("_dang_go", page.FileNameSuffix);

        harness.Clock.Advance(TimeSpan.FromSeconds(1));
        await page.WhenIdleAsync();
        Assert.Equal("_dang_go", (await harness.LoadSavedAsync()).FileNameSuffix);
    }

    [Fact]
    public async Task Changed_WhileTheSuffixIsUnusable_KeepsTheTextAndTheErrorAsync()
    {
        SettingsHarness harness = Create();
        SettingsViewModel page = harness.ViewModel;
        page.FileNameSuffix = "a|b";

        await harness.Service.UpdateAsync(settings => settings with { FileNameSuffix = "_khac" }, Token);

        Assert.Equal("a|b", page.FileNameSuffix);
        Assert.True(page.HasSuffixError);
    }

    [Fact]
    public async Task Save_Fails_GoesBackToTheSavedValue_AndShowsAMessageAsync()
    {
        SettingsHarness harness = Create(blockedStore: true);
        SettingsViewModel page = harness.ViewModel;

        page.SelectedTheme = ThemeChoice.For(ThemePreference.Dark);
        page.HideValuesInReview = true;
        await page.WhenIdleAsync();

        Assert.Equal(ThemePreference.System, page.SelectedTheme.Value);
        Assert.False(page.HideValuesInReview);
        Assert.True(page.HasError);
        Assert.Equal(AppSettings.Default, harness.Service.Current);

        page.DismissErrorCommand.Execute(null);

        Assert.False(page.HasError);
    }

    [Fact]
    public async Task Save_StepperFails_GoesBackToTheAutomaticNumberAsync()
    {
        SettingsHarness harness = Create(blockedStore: true, cpuCount: 8);
        SettingsViewModel page = harness.ViewModel;

        page.IncreaseParallelCommand.Execute(null);
        await page.WhenIdleAsync();

        Assert.True(page.IsParallelAuto);
        Assert.Equal(4, page.ParallelFiles);
        Assert.True(page.HasError);
    }

    [Theory]
    [InlineData("0.1.0+abc123", "Phiên bản 0.1.0 · Windows x64")]
    [InlineData("0.1.0", "Phiên bản 0.1.0 · Windows x64")]
    [InlineData("1.2.3-beta.1+deadbeef", "Phiên bản 1.2.3-beta.1 · Windows x64")]
    [InlineData(null, "Phiên bản 0.0.0 · Windows x64")]
    [InlineData("+abc", "Phiên bản 0.0.0 · Windows x64")]
    public void VersionText_DropsTheBuildHash(string? informational, string expected)
    {
        SettingsViewModel page = Create(version: informational).ViewModel;

        Assert.Equal(expected, page.VersionText);
    }

    [Fact]
    public void VersionText_OfTheRealBuild_IsTheVersionOfTheProject()
    {
        var page = new SettingsViewModel(
            new SettingsService(new SettingsStore(Path.Combine(Path.GetTempPath(), "veil-never-written.json")), AppSettings.Default, null, null),
            new FakeFilePickerService(),
            new FakeDialogService(),
            new FakeShellService(),
            new FakeNavigationService(),
            new AppPaths("x", "y"),
            new FakeSecretStore(),
            new Veil.Core.Restoration.RecoveryKeyStore(Path.Combine(Path.GetTempPath(), "veil-never-written-keys")),
            new FakeLicenseTextLoader(),
            TimeProvider.System,
            NullLogger<SettingsViewModel>.Instance);

        Version version = typeof(SettingsViewModel).Assembly.GetName().Version!;
        Assert.Equal($"Phiên bản {version.ToString(3)} · Windows x64", page.VersionText);
        page.Dispose();
    }

    [Fact]
    public void OpenLogFolder_CreatesTheFolder_AndOpensIt()
    {
        SettingsHarness harness = Create();
        Assert.False(Directory.Exists(harness.Paths.LogFolder));

        harness.ViewModel.OpenLogFolderCommand.Execute(null);

        Assert.True(Directory.Exists(harness.Paths.LogFolder));
        Assert.Equal([harness.Paths.LogFolder], harness.Shell.OpenedFolders);
        Assert.False(harness.ViewModel.HasError);
    }

    [Fact]
    public void OpenLogFolder_TheShellFails_ShowsAMessage()
    {
        SettingsHarness harness = Create();
        harness.Shell.Succeeds = false;

        harness.ViewModel.OpenLogFolderCommand.Execute(null);

        Assert.True(harness.ViewModel.HasError);
    }

    [Fact]
    public async Task ShowLicenses_ShowsTheLicensesDialogAsync()
    {
        SettingsHarness harness = Create();
        harness.Dialogs.OnShow = content => ((LicensesDialogViewModel)content).CloseCommand.Execute(null);

        await harness.ViewModel.ShowLicensesCommand.ExecuteAsync(null);

        LicensesDialogViewModel dialog = Assert.IsType<LicensesDialogViewModel>(Assert.Single(harness.Dialogs.Shown));
        Assert.NotEmpty(dialog.Entries);
        Assert.True(dialog.IsClosed);
    }

    [Fact]
    public async Task Dispose_StopsListeningAsync()
    {
        SettingsHarness harness = Create();
        harness.ViewModel.Dispose();

        await harness.Service.UpdateAsync(settings => settings with { Theme = ThemePreference.Dark }, Token);

        Assert.Equal(ThemePreference.System, harness.ViewModel.SelectedTheme.Value);
    }
}
