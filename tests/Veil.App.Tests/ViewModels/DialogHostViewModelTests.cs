using Veil.App.Services;
using Veil.App.ViewModels;
using Veil.App.ViewModels.Dialogs;
using Xunit;

namespace Veil.App.Tests.ViewModels;

public sealed class DialogHostViewModelTests
{
    [Fact]
    public void NewViewModel_IsClosed()
    {
        using var host = new DialogHostViewModel();

        Assert.False(host.IsOpen);
        Assert.Equal(string.Empty, host.Title);
    }

    [Fact]
    public async Task ConfirmAsync_ShowsTheTextsUntilAnsweredAsync()
    {
        using var host = new DialogHostViewModel();

        Task<bool> answer = host.ConfirmAsync("Title", "Message", "Yes", "No", TestContext.Current.CancellationToken);

        Assert.False(answer.IsCompleted);
        Assert.True(host.IsOpen);
        Assert.Equal(["Title", "Message", "Yes", "No"], [host.Title, host.Message, host.PrimaryText, host.CloseText]);

        host.ConfirmCommand.Execute(null);

        Assert.True(await answer);
        Assert.False(host.IsOpen);
    }

    [Fact]
    public async Task ConfirmAsync_CloseCommand_ReturnsFalseAsync()
    {
        using var host = new DialogHostViewModel();

        Task<bool> answer = host.ConfirmAsync("Title", "Message", "Yes", "No", TestContext.Current.CancellationToken);
        host.CloseCommand.Execute(null);

        Assert.False(await answer);
        Assert.False(host.IsOpen);
    }

    [Fact]
    public async Task ConfirmAsync_SecondCallWhileOpen_WaitsForTheFirstAsync()
    {
        using var host = new DialogHostViewModel();

        Task<bool> first = host.ConfirmAsync("First", "m", "Yes", "No", TestContext.Current.CancellationToken);
        Task<bool> second = host.ConfirmAsync("Second", "m", "Yes", "No", TestContext.Current.CancellationToken);

        Assert.Equal("First", host.Title);
        Assert.False(second.IsCompleted);

        host.CloseCommand.Execute(null);
        Assert.False(await first);

        // The second dialog replaces the first; the answer to the first one must not leak into it.
        await WaitUntilAsync(() => host.Title == "Second");
        Assert.True(host.IsOpen);
        Assert.False(second.IsCompleted);

        host.ConfirmCommand.Execute(null);
        Assert.True(await second);
        Assert.False(host.IsOpen);
    }

    [Fact]
    public async Task ConfirmAsync_CancelledWhileOpen_ClosesAndThrowsAsync()
    {
        using var host = new DialogHostViewModel();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        Task<bool> answer = host.ConfirmAsync("Title", "Message", "Yes", "No", cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answer);
        Assert.False(host.IsOpen);
    }

    [Fact]
    public async Task ConfirmAsync_CancelledWhileQueued_LeavesTheQueueAsync()
    {
        using var host = new DialogHostViewModel();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        Task<bool> first = host.ConfirmAsync("First", "m", "Yes", "No", TestContext.Current.CancellationToken);
        Task<bool> queued = host.ConfirmAsync("Queued", "m", "Yes", "No", cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.Equal("First", host.Title);

        host.ConfirmCommand.Execute(null);
        Assert.True(await first);
        Assert.False(host.IsOpen);
    }

    [Fact]
    public void Commands_WithoutDialog_DoNothing()
    {
        using var host = new DialogHostViewModel();

        host.ConfirmCommand.Execute(null);
        host.CloseCommand.Execute(null);

        Assert.False(host.IsOpen);
    }

    [Theory]
    [InlineData("", "m", "Yes", "No")]
    [InlineData("t", "m", " ", "No")]
    [InlineData("t", "m", "Yes", "")]
    public async Task ConfirmAsync_BlankText_ThrowsAsync(string title, string message, string primary, string close)
    {
        using var host = new DialogHostViewModel();

        await Assert.ThrowsAsync<ArgumentException>(() => host.ConfirmAsync(title, message, primary, close, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DialogService_ConfirmAsync_ShowsTheDialogOfTheHostAsync()
    {
        using var host = new DialogHostViewModel();
        var service = new DialogService(host);

        Task<bool> answer = service.ConfirmAsync("Đổi bộ quy tắc?", "Quét lại 3 file?", "Quét lại", "Giữ bộ cũ", TestContext.Current.CancellationToken);

        Assert.True(host.IsOpen);
        Assert.Equal("Đổi bộ quy tắc?", host.Title);
        Assert.Equal("Quét lại", host.PrimaryText);

        host.ConfirmCommand.Execute(null);
        Assert.True(await answer);
    }

    [Fact]
    public void DialogService_NullHost_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new DialogService(null!));

    [Fact]
    public async Task ShowAsync_ShowsTheContentUntilItClosesAsync()
    {
        using var host = new DialogHostViewModel();
        var content = new TestContent("Nội dung");

        Task<int> answer = host.ShowAsync(content, TestContext.Current.CancellationToken);

        Assert.True(host.IsOpen);
        Assert.Same(content, host.Content);
        Assert.True(host.HasContent);
        Assert.False(host.IsConfirmation);
        Assert.Equal("Nội dung", host.Title);
        Assert.Equal(300, host.MaxCardWidth);
        Assert.False(answer.IsCompleted);

        content.Close(7);

        Assert.Equal(7, await answer);
        Assert.False(host.IsOpen);
        Assert.Null(host.Content);
        Assert.True(host.IsConfirmation);
    }

    [Fact]
    public async Task ShowAsync_CancelCommand_ReturnsTheDefaultResultAsync()
    {
        using var host = new DialogHostViewModel();
        var content = new TestContent("Nội dung");

        Task<int> answer = host.ShowAsync(content, TestContext.Current.CancellationToken);
        host.CloseCommand.Execute(null);

        Assert.Equal(0, await answer);
        Assert.False(host.IsOpen);
        Assert.True(content.IsClosed);
    }

    [Fact]
    public async Task ShowAsync_ConfirmCommand_RunsThePrimaryActionOfTheContentAsync()
    {
        using var host = new DialogHostViewModel();
        var content = new TestContent("Nội dung");

        Task<int> answer = host.ShowAsync(content, TestContext.Current.CancellationToken);
        host.ConfirmCommand.Execute(null);

        Assert.Equal(42, await answer);
    }

    [Fact]
    public async Task ShowAsync_ConfirmCommand_WhenTheContentCannotAccept_DoesNothingAsync()
    {
        using var host = new DialogHostViewModel();
        var content = new TestContent("Nội dung") { Accepts = false };

        Task<int> answer = host.ShowAsync(content, TestContext.Current.CancellationToken);
        host.ConfirmCommand.Execute(null);

        Assert.False(answer.IsCompleted);
        Assert.True(host.IsOpen);

        host.CloseCommand.Execute(null);
        Assert.Equal(0, await answer);
    }

    [Fact]
    public async Task ShowAsync_QueuesBehindAConfirmationAndTheOtherWayRoundAsync()
    {
        using var host = new DialogHostViewModel();
        var content = new TestContent("Nội dung");

        Task<bool> confirm = host.ConfirmAsync("First", "m", "Yes", "No", TestContext.Current.CancellationToken);
        Task<int> shown = host.ShowAsync(content, TestContext.Current.CancellationToken);

        Assert.Equal("First", host.Title);
        Assert.Null(host.Content);
        Assert.False(shown.IsCompleted);

        host.ConfirmCommand.Execute(null);
        Assert.True(await confirm);

        await WaitUntilAsync(() => host.Content is not null);
        Assert.Equal("Nội dung", host.Title);
        Task<bool> second = host.ConfirmAsync("Second", "m", "Yes", "No", TestContext.Current.CancellationToken);
        Assert.Equal("Nội dung", host.Title);

        content.Close(1);
        Assert.Equal(1, await shown);

        await WaitUntilAsync(() => host.Title == "Second");
        Assert.Null(host.Content);
        host.CloseCommand.Execute(null);
        Assert.False(await second);
    }

    [Fact]
    public async Task ShowAsync_CancelledWhileOpen_ClosesTheContentAndThrowsAsync()
    {
        using var host = new DialogHostViewModel();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var content = new TestContent("Nội dung");

        Task<int> answer = host.ShowAsync(content, cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answer);
        Assert.False(host.IsOpen);
        Assert.Null(host.Content);
        Assert.True(content.IsClosed);
    }

    [Fact]
    public async Task ShowAsync_CancelledWhileQueued_LeavesTheQueueAsync()
    {
        using var host = new DialogHostViewModel();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        Task<bool> first = host.ConfirmAsync("First", "m", "Yes", "No", TestContext.Current.CancellationToken);
        Task<int> queued = host.ShowAsync(new TestContent("Nội dung"), cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.Equal("First", host.Title);

        host.ConfirmCommand.Execute(null);
        Assert.True(await first);
        Assert.False(host.IsOpen);
    }

    [Fact]
    public async Task ShowAsync_NullContent_ThrowsAsync()
    {
        using var host = new DialogHostViewModel();

        await Assert.ThrowsAsync<ArgumentNullException>(() => host.ShowAsync<int>(null!, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DialogService_ShowAsync_ShowsTheContentInTheHostAsync()
    {
        using var host = new DialogHostViewModel();
        var service = new DialogService(host);
        var content = new PromptDialogViewModel("Tạo bộ quy tắc", "Tên", "Mới", "Tạo", "Hủy");

        Task<string?> answer = service.ShowAsync(content, TestContext.Current.CancellationToken);

        Assert.True(host.IsOpen);
        Assert.Equal("Tạo bộ quy tắc", host.Title);

        host.ConfirmCommand.Execute(null);
        Assert.Equal("Mới", await answer);
    }

    private sealed class TestContent(string title) : DialogContentViewModel<int>
    {
        public override string Title { get; } = title;

        public override double MaxWidth => 300;

        public bool Accepts { get; set; } = true;

        public override bool CanAccept => Accepts;

        protected override Task AcceptAsync()
        {
            Close(42);
            return Task.CompletedTask;
        }
    }
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }
}
