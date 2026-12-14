using Veil.App.ViewModels;

namespace Veil.App.Services;

/// <summary>Shows dialogs through the <see cref="DialogHostViewModel"/> that the overlay in the main window displays.</summary>
public sealed class DialogService : IDialogService
{
    private readonly DialogHostViewModel _host;

    /// <summary>Initializes the service.</summary>
    /// <param name="host">The view model of the dialog overlay.</param>
    public DialogService(DialogHostViewModel host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
    }

    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string title, string message, string primaryText, string closeText, CancellationToken ct = default) =>
        _host.ConfirmAsync(title, message, primaryText, closeText, ct);
}
