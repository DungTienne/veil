using Veil.App.ViewModels;
using Veil.Core.Model;
using Veil.Core.Pipeline;
using Veil.Core.Profiles;
using Xunit;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>Changing the profile on the clean files page: the question, the rescan and putting the old choice back.</summary>
public sealed class CleanFilesViewModelProfileTests : IDisposable
{
    private readonly CleanFilesHarness _harness = new();

    private CleanFilesViewModel ViewModel => _harness.ViewModel;

    public void Dispose() => _harness.Dispose();

    private async Task SaveOtherProfileAsync()
    {
        Profile other = DefaultProfile.Create("Khác") with
        {
            Rules = [.. DefaultProfile.Create("x").Rules, PasteTextTestData.KeywordPseudonymRule("c1", "Tên KH", "Minh Phát")],
        };
        await _harness.SaveProfileAsync(other);
    }

    [Fact]
    public async Task SelectProfile_WithResults_AsksThenScansAgainWithTheNewProfileAsync()
    {
        await SaveOtherProfileAsync();
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");

        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();
        await _harness.WaitForScanAsync();

        (string title, string message, string primary, string close) = Assert.Single(_harness.Dialogs.Questions);
        Assert.Equal("Đổi bộ quy tắc?", title);
        Assert.Equal("Quét lại 1 file với bộ quy tắc \"Khác\"? Kết quả quét hiện tại sẽ bị bỏ.", message);
        Assert.Equal("Quét lại", primary);
        Assert.Equal("Giữ bộ cũ", close);
        Assert.Equal("Khác", ViewModel.SelectedProfileName);
        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
        Assert.Equal(1, ViewModel.CustomRuleCount);
        Assert.Equal(["a.docx", "a.docx"], _harness.Handler.Opened);
        Assert.True(_harness.Item("a.docx").IsOk);
        Assert.Equal("Khác", (await _harness.Settings.LoadAsync(TestContext.Current.CancellationToken)).LastProfileName);
    }

    [Fact]
    public async Task SelectProfile_Declined_PutsTheOldChoiceBackAndKeepsTheResultsAsync()
    {
        await SaveOtherProfileAsync();
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("a.docx");
        _harness.Dialogs.Answer = false;

        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();

        Assert.Single(_harness.Dialogs.Questions);
        Assert.Equal("Mặc định", ViewModel.SelectedProfileName);
        Assert.Equal("Mặc định", ViewModel.ScanProfile.Name);
        Assert.True(_harness.Item("a.docx").IsOk);
        Assert.Single(_harness.Handler.Opened);
        Assert.Null((await _harness.Settings.LoadAsync(TestContext.Current.CancellationToken)).LastProfileName);
    }

    [Fact]
    public async Task SelectProfile_NoFilesYet_SwitchesWithoutAskingAndRemembersItAsync()
    {
        await SaveOtherProfileAsync();
        await _harness.StartAsync();

        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();

        Assert.Empty(_harness.Dialogs.Questions);
        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
        Assert.Equal("Khác", (await _harness.Settings.LoadAsync(TestContext.Current.CancellationToken)).LastProfileName);

        await _harness.AddAndScanAsync("a.docx");

        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
        Assert.True(_harness.Item("a.docx").IsOk);
    }

    [Fact]
    public async Task SelectProfile_WhileScanning_CancelsTheRoundAndScansEverythingAgainAsync()
    {
        await SaveOtherProfileAsync();
        await _harness.StartAsync();
        await _harness.AddAndScanAsync("done.docx");
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx", "b.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();
        gate.Release();
        await _harness.WaitForScanAsync();

        Assert.Single(_harness.Dialogs.Questions);
        Assert.True(ViewModel.IsFinished);
        Assert.All(ViewModel.Files, file => Assert.True(file.IsOk));
        Assert.Equal(2, _harness.Handler.Opened.Count(name => name == "a.docx"));
        Assert.Equal(2, _harness.Handler.Opened.Count(name => name == "done.docx"));
        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
    }

    [Fact]
    public async Task SelectProfile_FilesStillWaiting_RestartsTheRoundWithoutAskingAsync()
    {
        await SaveOtherProfileAsync();
        await _harness.StartAsync();
        ScriptedDocxHandler.Gate gate = _harness.Handler.Block("a.docx");
        await _harness.AddAsync("a.docx");
        await CleanFilesHarness.WaitAsync(gate.Started);

        // Models the moment between adding a file and the first progress report: the round runs, the file shows as waiting
        // and has no result, so there is nothing to lose and no question, but the round must still be replaced.
        _harness.Item("a.docx").ResetToWaiting();
        ViewModel.SelectedProfileName = "Khác";
        await ViewModel.WhenProfileChangedAsync();
        gate.Release();
        await _harness.WaitForScanAsync();

        Assert.Empty(_harness.Dialogs.Questions);
        Assert.Equal("Khác", ViewModel.ScanProfile.Name);
        Assert.True(_harness.Item("a.docx").IsOk);
    }

    [Fact]
    public async Task SelectProfile_ProfileCannotBeLoaded_PutsTheOldChoiceBackAsync()
    {
        await _harness.StartAsync();

        ViewModel.SelectedProfileName = "Không có";
        await ViewModel.WhenProfileChangedAsync();

        Assert.Equal("Mặc định", ViewModel.SelectedProfileName);
        Assert.Equal("Mặc định", ViewModel.ScanProfile.Name);
    }
}
