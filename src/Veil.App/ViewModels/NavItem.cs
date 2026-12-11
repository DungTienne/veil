namespace Veil.App.ViewModels;

/// <summary>One entry of the navigation rail.</summary>
/// <param name="Key">The page this entry opens.</param>
/// <param name="Label">Localized label shown under the icon.</param>
/// <param name="IconName">Icon name; the view resolves <c>Icon.&lt;name&gt;.regular/filled</c> resources.</param>
/// <param name="IsVisible">False keeps the entry registered but hides it (the compare page, phase 2).</param>
/// <param name="IsFooter">True pins the entry to the bottom of the rail.</param>
public sealed record NavItem(NavKey Key, string Label, string IconName, bool IsVisible = true, bool IsFooter = false);
