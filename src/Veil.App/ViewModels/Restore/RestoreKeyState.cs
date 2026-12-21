namespace Veil.App.ViewModels.Restore;

/// <summary>Whether a recovery key of the list can be used.</summary>
public enum RestoreKeyState
{
    /// <summary>The key is not open: it needs its password.</summary>
    Locked,

    /// <summary>The key is being opened with the saved password.</summary>
    Opening,

    /// <summary>The key is open and its codes are known.</summary>
    Open,

    /// <summary>The key file cannot be read (damaged, or made by a newer version).</summary>
    Unreadable,
}
