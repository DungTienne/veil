using CommunityToolkit.Mvvm.Input;

namespace Veil.App.ViewModels.Dialogs;

/// <summary>
/// The content of a dialog that the overlay in the main window shows (see <see cref="DialogHostViewModel.ShowAsync{TResult}"/>).
/// The overlay owns Esc and Enter: Esc runs <see cref="Cancel"/>, Enter runs <see cref="AcceptCommand"/>.
/// </summary>
public abstract class DialogContentViewModel : ViewModelBase
{
    /// <summary>The widest the dialog card may be, in device independent pixels.</summary>
    public const double DefaultMaxWidth = 480;

    /// <summary>Initializes the commands.</summary>
    protected DialogContentViewModel()
    {
        AcceptCommand = new AsyncRelayCommand(AcceptAsync, () => CanAccept);
        CancelCommand = new RelayCommand(Cancel);
    }

    /// <summary>Gets the title of the dialog (also its accessible name).</summary>
    public abstract string Title { get; }

    /// <summary>Gets how wide the card of the dialog may be.</summary>
    public virtual double MaxWidth => DefaultMaxWidth;

    /// <summary>Gets a value indicating whether the primary action is possible now; the button is disabled and Enter does nothing otherwise.</summary>
    public virtual bool CanAccept => true;

    /// <summary>Gets the command of the primary button and of the Enter key.</summary>
    public IAsyncRelayCommand AcceptCommand { get; }

    /// <summary>Gets the command of the close button and of the Esc key.</summary>
    public IRelayCommand CancelCommand { get; }

    /// <summary>Closes the dialog without a result.</summary>
    public abstract void Cancel();

    /// <summary>Does the primary action; closes the dialog when it succeeds.</summary>
    /// <returns>A task that completes when the action is done.</returns>
    protected abstract Task AcceptAsync();

    /// <summary>Tells the button that <see cref="CanAccept"/> may have changed.</summary>
    protected void NotifyCanAcceptChanged()
    {
        OnPropertyChanged(nameof(CanAccept));
        AcceptCommand.NotifyCanExecuteChanged();
    }
}
