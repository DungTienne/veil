namespace Veil.App.ViewModels.Restore;

/// <summary>The step the file restore is in.</summary>
public enum RestoreStage
{
    /// <summary>Choosing the files and the key.</summary>
    Input,

    /// <summary>Reading the files with the chosen key.</summary>
    Analyzing,

    /// <summary>Waiting for the user to decide on the codes the AI bent.</summary>
    Review,

    /// <summary>Writing the restored files.</summary>
    Restoring,

    /// <summary>The restore is finished and the result is shown.</summary>
    Done,
}
