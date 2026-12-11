namespace Veil.Core.Profiles;

/// <summary>Where exported files are written.</summary>
public enum OutputFolderMode
{
    /// <summary>In a <see cref="AppSettings.OutputSubfolderName"/> subfolder next to each source file.</summary>
    SubfolderBesideSource,

    /// <summary>In the same folder as each source file.</summary>
    BesideSource,

    /// <summary>In the folder named by <see cref="AppSettings.CustomOutputFolder"/>.</summary>
    Custom,
}
