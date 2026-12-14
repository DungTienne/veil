namespace Veil.App.Services;

/// <summary>
/// Where the app keeps its data: the settings and profiles folder and the log folder. Normally <c>%APPDATA%\Veil</c> and
/// <c>%LOCALAPPDATA%\Veil\logs</c>; the environment variable <c>VEIL_DATA_DIR</c> (an absolute path) moves both below one folder.
/// </summary>
/// <param name="DataFolder">The folder of <c>settings.json</c> and the <c>profiles</c> folder.</param>
/// <param name="LogFolder">The folder of the log files.</param>
/// <param name="IsOverridden">Whether the folders come from <c>VEIL_DATA_DIR</c>.</param>
/// <param name="IsOverrideIgnored">Whether <c>VEIL_DATA_DIR</c> was set but not usable (not an absolute path), so the usual folders are used.</param>
public sealed record AppPaths(string DataFolder, string LogFolder, bool IsOverridden = false, bool IsOverrideIgnored = false)
{
    /// <summary>The name of the environment variable that sets the data folder.</summary>
    public const string DataFolderVariable = "VEIL_DATA_DIR";

    private const string AppFolderName = "Veil";
    private const string LogsFolderName = "logs";

    /// <summary>Works out the folders from the real environment.</summary>
    /// <returns>The folders in use.</returns>
    public static AppPaths FromEnvironment() => Resolve(
        Environment.GetEnvironmentVariable,
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Works out the folders; the environment is passed in so that tests control it.</summary>
    /// <param name="getVariable">Reads an environment variable (null when it is not set).</param>
    /// <param name="appDataFolder">The roaming application data folder (<c>%APPDATA%</c>).</param>
    /// <param name="localAppDataFolder">The local application data folder (<c>%LOCALAPPDATA%</c>).</param>
    /// <returns>
    /// The folders below <c>VEIL_DATA_DIR</c> when it is an absolute path (data in the folder itself, logs in <c>logs</c> inside it);
    /// otherwise the usual folders.
    /// </returns>
    public static AppPaths Resolve(Func<string, string?> getVariable, string appDataFolder, string localAppDataFolder)
    {
        ArgumentNullException.ThrowIfNull(getVariable);
        ArgumentException.ThrowIfNullOrWhiteSpace(appDataFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(localAppDataFolder);

        string? configured = getVariable(DataFolderVariable)?.Trim();
        bool ignored = false;
        if (!string.IsNullOrEmpty(configured))
        {
            // A relative path would depend on the folder the app was started from, so it is not accepted.
            if (Path.IsPathFullyQualified(configured))
            {
                string dataFolder = Path.GetFullPath(configured);
                return new AppPaths(dataFolder, Path.Combine(dataFolder, LogsFolderName), IsOverridden: true);
            }

            ignored = true;
        }

        return new AppPaths(
            Path.Combine(appDataFolder, AppFolderName),
            Path.Combine(localAppDataFolder, AppFolderName, LogsFolderName),
            IsOverrideIgnored: ignored);
    }
}
