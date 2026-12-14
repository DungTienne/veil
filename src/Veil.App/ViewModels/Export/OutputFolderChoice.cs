using Veil.App.Resources;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels.Export;

/// <summary>One entry of the "save to" drop-down of the export screen.</summary>
/// <param name="Mode">The output folder mode the entry stands for.</param>
/// <param name="Label">The text of the entry.</param>
public sealed record OutputFolderChoice(OutputFolderMode Mode, string Label)
{
    /// <summary>Gets a value indicating whether choosing this entry asks the user for a folder.</summary>
    public bool IsCustom => Mode == OutputFolderMode.Custom;

    /// <inheritdoc />
    public override string ToString() => Label; // The text a screen reader reads for the selected item.

    /// <summary>Gets the three entries in the order of the drop-down.</summary>
    public static IReadOnlyList<OutputFolderChoice> All { get; } =
    [
        new OutputFolderChoice(OutputFolderMode.SubfolderBesideSource, Strings.Export_Folder_Subfolder_Text),
        new OutputFolderChoice(OutputFolderMode.BesideSource, Strings.Export_Folder_Beside_Text),
        new OutputFolderChoice(OutputFolderMode.Custom, Strings.Export_Folder_Custom_Text),
    ];

    /// <summary>Gets the entry of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The entry; the first one for a mode that is not known.</returns>
    public static OutputFolderChoice For(OutputFolderMode mode) => All.FirstOrDefault(choice => choice.Mode == mode) ?? All[0];
}
