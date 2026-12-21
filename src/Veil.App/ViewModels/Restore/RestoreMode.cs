namespace Veil.App.ViewModels.Restore;

/// <summary>What the restore page restores: files an AI returned, or a text the user pastes.</summary>
public enum RestoreMode
{
    /// <summary>Word and Excel files.</summary>
    Files,

    /// <summary>A text pasted from the answer of an AI (F19).</summary>
    Text,
}
