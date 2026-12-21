namespace Veil.App.ViewModels.Restore;

/// <summary>Where a file of the restore list is in the search for codes.</summary>
public enum RestoreFileState
{
    /// <summary>Added, not read yet.</summary>
    Waiting,

    /// <summary>Being read.</summary>
    Reading,

    /// <summary>Read; its codes are known.</summary>
    Ready,

    /// <summary>Could not be read (see the error text of the row).</summary>
    Failed,
}
