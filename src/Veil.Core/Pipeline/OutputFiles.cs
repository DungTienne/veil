using Veil.Core.Documents;

namespace Veil.Core.Pipeline;

/// <summary>
/// The file steps that every writer of new files shares (the export and the restore): a hidden temporary file next to the final
/// place, a move that never replaces a file, and the mapping of I/O exceptions to expected error codes.
/// </summary>
internal static class OutputFiles
{
    // Win32 errors: a file that another program has open (sharing and lock violation), and a full disk.
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ErrorHandleDiskFull = 39;
    private const int ErrorDiskFull = 112;

    // How often a file is moved again under the next number when its name was taken in the meantime.
    private const int MaxMoveAttempts = 5;

    /// <summary>Gets the path of a hidden temporary file next to the output, with the same extension so that it can be read by type.</summary>
    /// <param name="outputPath">The final path of the new file.</param>
    /// <returns>The temporary path; <c>~veil-</c> marks it as ours.</returns>
    public static string TempPathFor(string outputPath) =>
        Path.Combine(Path.GetDirectoryName(outputPath)!, $"~veil-{Guid.NewGuid():N}{Path.GetExtension(outputPath)}");

    /// <summary>Creates the hidden temporary file.</summary>
    /// <param name="tempPath">The path from <see cref="TempPathFor"/>.</param>
    /// <returns>The open stream; null when the folder or the file cannot be created.</returns>
    public static FileStream? TryCreateTemp(string tempPath)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);
            var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            try
            {
                File.SetAttributes(tempPath, FileAttributes.Hidden);
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Moves the temporary file to its name without ever replacing a file. When the name was taken in the meantime, the next free
    /// number is used.
    /// </summary>
    /// <param name="resolver">Picks the next free name.</param>
    /// <param name="sourcePath">The source file the name is for.</param>
    /// <param name="tempPath">The finished temporary file.</param>
    /// <param name="outputPath">The name that was reserved.</param>
    /// <returns>The final path, or null when the file cannot be moved.</returns>
    public static string? MoveIntoPlace(OutputPathResolver resolver, string sourcePath, string tempPath, string outputPath)
    {
        string finalPath = outputPath;
        for (int attempt = 1; attempt <= MaxMoveAttempts; attempt++)
        {
            try
            {
                File.Move(tempPath, finalPath, overwrite: false);
                return finalPath;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!File.Exists(finalPath) || !resolver.TryReserve(sourcePath, out string? next, out _))
                {
                    return null;
                }

                finalPath = next;
            }
        }

        return null;
    }

    /// <summary>The new file is complete: it is shown again (the temporary file was hidden) and measured. Neither is critical.</summary>
    /// <param name="path">The final path.</param>
    /// <returns>The size in bytes, or null when it could not be read.</returns>
    public static long? FinishOutput(string path)
    {
        try
        {
            FileAttributes attributes = File.GetAttributes(path) & ~FileAttributes.Hidden;
            File.SetAttributes(path, attributes == 0 ? FileAttributes.Normal : attributes);
            return new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Deletes a file, ignoring the failure: the failure that got us here is the one worth reporting.</summary>
    /// <param name="path">The file to delete.</param>
    public static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    /// <summary>
    /// Maps the exceptions that mean an expected problem with the files. A full disk is a problem of the destination; a lock or a
    /// refused access while reading or writing is reported as <see cref="FileErrorCode.Locked"/>.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="code">The code when the method returns true.</param>
    /// <returns>True when the exception is an expected problem.</returns>
    public static bool TryMapIoError(Exception exception, out FileErrorCode code)
    {
        switch (exception)
        {
            case FileNotFoundException or DirectoryNotFoundException:
                code = FileErrorCode.NotFound;
                return true;
            case UnauthorizedAccessException:
                code = FileErrorCode.Locked;
                return true;
            case IOException io when (io.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation:
                code = FileErrorCode.Locked;
                return true;
            case IOException io when (io.HResult & 0xFFFF) is ErrorDiskFull or ErrorHandleDiskFull:
                code = FileErrorCode.OutputNotWritable;
                return true;
            default:
                code = default;
                return false;
        }
    }
}
