using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;

namespace Veil.App.Services;

/// <summary>Reads and writes the clipboard of the main window's <see cref="TopLevel"/>.</summary>
/// <remarks>
/// The Windows clipboard can be open by another process (a clipboard manager, remote desktop, an automation tool) for a moment;
/// the system call then fails with a <see cref="COMException"/> (CLIPBRD_E_CANT_OPEN). The failure is transient, so each call is
/// repeated a few times before it is reported.
/// </remarks>
public sealed class ClipboardService : IClipboardService
{
    // About 0.4 s in total: long enough for another program to let go, short enough that the Copy button still feels instant.
    internal const int MaxAttempts = 5;
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

    /// <inheritdoc />
    public async Task<string?> GetTextAsync() =>
        GetClipboard() is { } clipboard
            ? await RetryAsync(() => clipboard.TryGetTextAsync(), MaxAttempts, RetryDelay)
            : null;

    /// <inheritdoc />
    public async Task SetTextAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (GetClipboard() is { } clipboard)
        {
            await RetryAsync(async () =>
            {
                await clipboard.SetTextAsync(text);
                return true;
            }, MaxAttempts, RetryDelay);
        }
    }

    /// <summary>Runs an operation again when the clipboard is busy (a <see cref="COMException"/>); other failures are not retried.</summary>
    /// <typeparam name="T">The result of the operation.</typeparam>
    /// <param name="operation">The clipboard call.</param>
    /// <param name="maxAttempts">How many times to try in total.</param>
    /// <param name="delay">How long to wait between two tries.</param>
    /// <param name="timeProvider">The clock of the wait; null uses the real one.</param>
    /// <returns>The result of the first try that works. The last <see cref="COMException"/> is thrown when every try failed.</returns>
    internal static async Task<T> RetryAsync<T>(Func<Task<T>> operation, int maxAttempts, TimeSpan delay, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (COMException) when (attempt < maxAttempts)
            {
                await Task.Delay(delay, timeProvider ?? TimeProvider.System);
            }
        }
    }

    // Resolved on every call: the window exists only after the application lifetime has started.
    private static IClipboard? GetClipboard() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }
            ? TopLevel.GetTopLevel(window)?.Clipboard
            : null;
}
