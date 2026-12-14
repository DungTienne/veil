namespace Veil.App.Services;

/// <summary>Reads the texts of the licenses that are embedded in the application, so the license dialog works offline.</summary>
public interface ILicenseTextLoader
{
    /// <summary>Reads one embedded text.</summary>
    /// <param name="assetPath">The path below the <c>Assets</c> folder, with forward slashes (for example <c>Licenses/MIT.txt</c>).</param>
    /// <returns>The text of the file.</returns>
    string Load(string assetPath);
}
