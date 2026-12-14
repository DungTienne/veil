using Veil.App.ViewModels.Dialogs;
using Xunit;

namespace Veil.App.Tests.ViewModels.Dialogs;

public sealed class PromptDialogViewModelTests
{
    private static PromptDialogViewModel Create(string initialText = "", Func<string, Task<string?>>? validator = null) =>
        new("Tạo bộ quy tắc", "Tên bộ quy tắc", initialText, "Tạo", "Hủy", validator);

    [Fact]
    public void New_ShowsTheTextsAndStartsWithTheInitialText()
    {
        PromptDialogViewModel dialog = Create("Hợp đồng");

        Assert.Equal(["Tạo bộ quy tắc", "Tên bộ quy tắc", "Tạo", "Hủy", "Hợp đồng"], [dialog.Title, dialog.Label, dialog.PrimaryText, dialog.CloseText, dialog.Text]);
        Assert.False(dialog.HasError);
        Assert.False(dialog.IsClosed);
        Assert.Equal(480, dialog.MaxWidth);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CanAccept_BlankText_IsFalseUntilSomethingIsTyped(string text)
    {
        PromptDialogViewModel dialog = Create(text);
        var canExecuteChanged = 0;
        dialog.AcceptCommand.CanExecuteChanged += (_, _) => canExecuteChanged++;

        Assert.False(dialog.CanAccept);
        Assert.False(dialog.AcceptCommand.CanExecute(null));

        dialog.Text = "Tên";

        Assert.True(dialog.CanAccept);
        Assert.True(dialog.AcceptCommand.CanExecute(null));
        Assert.True(canExecuteChanged > 0);
    }

    [Fact]
    public async Task Accept_ClosesWithTheTrimmedTextAsync()
    {
        PromptDialogViewModel dialog = Create("  Hợp đồng  ");

        await dialog.AcceptCommand.ExecuteAsync(null);

        Assert.True(dialog.IsClosed);
        Assert.Equal("Hợp đồng", await dialog.Completion);
    }

    [Fact]
    public async Task Cancel_ClosesWithoutAResultAsync()
    {
        PromptDialogViewModel dialog = Create("Tên");

        dialog.CancelCommand.Execute(null);

        Assert.True(dialog.IsClosed);
        Assert.Null(await dialog.Completion);
    }

    [Fact]
    public async Task Accept_ValidatorRejects_ShowsTheErrorAndStaysOpenAsync()
    {
        var received = new List<string>();
        PromptDialogViewModel dialog = Create("  Trùng  ", text =>
        {
            received.Add(text);
            return Task.FromResult<string?>("Đã có bộ quy tắc khác dùng tên này.");
        });

        await dialog.AcceptCommand.ExecuteAsync(null);

        Assert.False(dialog.IsClosed);
        Assert.Equal("Đã có bộ quy tắc khác dùng tên này.", dialog.ErrorText);
        Assert.True(dialog.HasError);
        Assert.Equal(["Trùng"], received);
        Assert.True(dialog.CanAccept);
    }

    [Fact]
    public async Task Typing_AfterAnError_ClearsItAndAcceptsAgainAsync()
    {
        var answers = new Queue<string?>(["Lỗi", null]);
        PromptDialogViewModel dialog = Create("Tên", _ => Task.FromResult(answers.Dequeue()));
        await dialog.AcceptCommand.ExecuteAsync(null);

        dialog.Text = "Tên khác";

        Assert.Null(dialog.ErrorText);
        Assert.False(dialog.HasError);

        await dialog.AcceptCommand.ExecuteAsync(null);

        Assert.Equal("Tên khác", await dialog.Completion);
    }

    [Fact]
    public async Task Accept_WhileTheValidatorRuns_IsDisabledAndIgnoresAnotherAcceptAsync()
    {
        var release = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        PromptDialogViewModel dialog = Create("Tên", _ =>
        {
            calls++;
            return release.Task;
        });

        Task first = dialog.AcceptCommand.ExecuteAsync(null);

        Assert.False(dialog.CanAccept);
        Assert.False(dialog.AcceptCommand.CanExecute(null));

        release.SetResult(null);
        await first;

        Assert.Equal(1, calls);
        Assert.True(dialog.IsClosed);
    }

    [Fact]
    public async Task Accept_AfterClosed_DoesNothingAsync()
    {
        var calls = 0;
        PromptDialogViewModel dialog = Create("Tên", _ =>
        {
            calls++;
            return Task.FromResult<string?>(null);
        });
        dialog.Cancel();

        await dialog.AcceptCommand.ExecuteAsync(null);

        Assert.Equal(0, calls);
        Assert.Null(await dialog.Completion);
    }

    [Fact]
    public void Constructor_BlankTexts_Throw()
    {
        Assert.Throws<ArgumentException>(() => new PromptDialogViewModel(" ", "l", "", "p", "c"));
        Assert.Throws<ArgumentException>(() => new PromptDialogViewModel("t", "l", "", "", "c"));
        Assert.Throws<ArgumentException>(() => new PromptDialogViewModel("t", "l", "", "p", " "));
        Assert.Throws<ArgumentNullException>(() => new PromptDialogViewModel("t", null!, "", "p", "c"));
        Assert.Throws<ArgumentNullException>(() => new PromptDialogViewModel("t", "l", null!, "p", "c"));
    }
}
