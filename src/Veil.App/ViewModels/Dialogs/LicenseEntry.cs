namespace Veil.App.ViewModels.Dialogs;

/// <summary>One library or resource the application uses, with its license.</summary>
/// <param name="Name">The name of the library or resource.</param>
/// <param name="Version">The version in use, or null when it has none (a font, icons).</param>
/// <param name="LicenseName">The short name of the license (MIT, Apache-2.0, OFL-1.1).</param>
/// <param name="Copyright">The copyright line of the authors.</param>
/// <param name="Url">The home page of the project as text (not a link), or null.</param>
/// <param name="FullText">The full text of the license (or the credit note).</param>
public sealed record LicenseEntry(string Name, string? Version, string LicenseName, string Copyright, string? Url, string FullText)
{
    /// <summary>Gets the line under the name in the list: the version and the license.</summary>
    public string Subtitle => string.IsNullOrEmpty(Version) ? LicenseName : Version + " · " + LicenseName;

    /// <inheritdoc />
    public override string ToString() => Name + ", " + Subtitle; // The text a screen reader reads for the item.
}
