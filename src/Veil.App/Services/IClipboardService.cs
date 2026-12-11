namespace Veil.App.Services;

/// <summary>Reads and writes plain text on the system clipboard.</summary>
public interface IClipboardService
{
    /// <summary>Gets the text on the clipboard.</summary>
    /// <returns>The text, or null when the clipboard holds no text or cannot be read.</returns>
    Task<string?> GetTextAsync();

    /// <summary>Replaces the clipboard content with a text.</summary>
    /// <param name="text">The text to copy.</param>
    Task SetTextAsync(string text);
}
