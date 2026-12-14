namespace Veil.App.ViewModels.Export;

/// <summary>The step the export screen is in. It only moves forward: there is no way back to the review after the export.</summary>
public enum ExportStage
{
    /// <summary>The user chooses where to save and what to remove; nothing is written yet.</summary>
    Options,

    /// <summary>The files are being written and checked.</summary>
    Running,

    /// <summary>The export has ended (also when it was cancelled): the results of the files are shown.</summary>
    Done,
}
