using System.Text;
using Avalonia.Platform;

namespace Veil.App.Services;

/// <summary>Reads license texts from the Avalonia resources of the application (<c>avares://Veil/Assets/...</c>).</summary>
public sealed class AvaloniaLicenseTextLoader : ILicenseTextLoader
{
    // The assembly name of the application is "Veil".
    private const string AssetRoot = "avares://Veil/Assets/";

    /// <inheritdoc />
    public string Load(string assetPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assetPath);

        using Stream stream = AssetLoader.Open(new Uri(AssetRoot + assetPath.TrimStart('/')));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
