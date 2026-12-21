namespace Veil.App.ViewModels;

/// <summary>Identifies a page reachable from the navigation rail.</summary>
public enum NavKey
{
    /// <summary>Clean files page.</summary>
    CleanFiles,

    /// <summary>Paste text page.</summary>
    PasteText,

    /// <summary>Restore page: puts the original values back into what an AI returned.</summary>
    Restore,

    /// <summary>Rules page.</summary>
    Rules,

    /// <summary>Compare two files page (phase 2).</summary>
    Compare,

    /// <summary>Settings page.</summary>
    Settings,
}
