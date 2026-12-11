using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;

namespace Veil.App.Services;

/// <summary>Reads and writes the clipboard of the main window's <see cref="TopLevel"/>.</summary>
public sealed class ClipboardService : IClipboardService
{
    /// <inheritdoc />
    public async Task<string?> GetTextAsync() =>
        GetClipboard() is { } clipboard ? await clipboard.TryGetTextAsync() : null;

    /// <inheritdoc />
    public async Task SetTextAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (GetClipboard() is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    // Resolved on every call: the window exists only after the application lifetime has started.
    private static IClipboard? GetClipboard() =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: { } window }
            ? TopLevel.GetTopLevel(window)?.Clipboard
            : null;
}
