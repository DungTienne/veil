namespace Veil.Core.Pipeline;

/// <summary>
/// The last write time and size of a file at one moment. Two stamps of the same path differ when the file was edited in
/// between, which tells the export that a scan result is out of date.
/// </summary>
/// <param name="LastWriteTimeUtc">When the file was last written, in UTC.</param>
/// <param name="Length">Size of the file in bytes.</param>
public sealed record FileStamp(DateTime LastWriteTimeUtc, long Length)
{
    /// <summary>Reads the stamp of a file.</summary>
    /// <param name="path">Path of the file.</param>
    /// <exception cref="FileNotFoundException">The file or its folder does not exist.</exception>
    public static FileStamp Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var info = new FileInfo(path);

        // Length throws FileNotFoundException for a missing file (LastWriteTimeUtc would give a placeholder date).
        long length = info.Length;
        return new FileStamp(info.LastWriteTimeUtc, length);
    }
}
