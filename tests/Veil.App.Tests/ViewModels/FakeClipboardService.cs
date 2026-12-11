using Veil.App.Services;

namespace Veil.App.Tests.ViewModels;

/// <summary>Hand-written clipboard fake: holds the text in memory and can be told to fail.</summary>
internal sealed class FakeClipboardService : IClipboardService
{
    /// <summary>Gets or sets the text the fake clipboard holds.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets a value indicating whether every call throws.</summary>
    public bool Fails { get; set; }

    /// <summary>Gets how many times text was written.</summary>
    public int SetCount { get; private set; }

    /// <inheritdoc />
    public Task<string?> GetTextAsync() =>
        Fails ? Task.FromException<string?>(new InvalidOperationException("Clipboard unavailable.")) : Task.FromResult(Text);

    /// <inheritdoc />
    public Task SetTextAsync(string text)
    {
        if (Fails)
        {
            return Task.FromException(new InvalidOperationException("Clipboard unavailable."));
        }

        Text = text;
        SetCount++;
        return Task.CompletedTask;
    }
}
