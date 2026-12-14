using Veil.App.Resources;
using Veil.Core.Profiles;

namespace Veil.App.ViewModels.Settings;

/// <summary>One entry of the color theme drop-down of the settings page.</summary>
/// <param name="Value">The theme the entry stands for.</param>
/// <param name="Label">The text of the entry.</param>
public sealed record ThemeChoice(ThemePreference Value, string Label)
{
    /// <summary>Gets the three entries in the order of the drop-down.</summary>
    public static IReadOnlyList<ThemeChoice> All { get; } =
    [
        new ThemeChoice(ThemePreference.System, Strings.Settings_Theme_System_Text),
        new ThemeChoice(ThemePreference.Light, Strings.Settings_Theme_Light_Text),
        new ThemeChoice(ThemePreference.Dark, Strings.Settings_Theme_Dark_Text),
    ];

    /// <inheritdoc />
    public override string ToString() => Label; // The text a screen reader reads for the selected item.

    /// <summary>Gets the entry of a theme.</summary>
    /// <param name="value">The theme.</param>
    /// <returns>The entry; the first one for a theme that is not known.</returns>
    public static ThemeChoice For(ThemePreference value) => All.FirstOrDefault(choice => choice.Value == value) ?? All[0];
}
