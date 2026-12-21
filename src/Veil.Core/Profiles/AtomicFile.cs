namespace Veil.Core.Profiles;

/// <summary>Writes a file so that readers never see a half-written file.</summary>
internal static class AtomicFile
{
    /// <summary>
    /// Writes <paramref name="content"/> to a temporary file in the same folder, then moves it over
    /// <paramref name="path"/>. The folder is created when missing; the temporary file is removed on any failure.
    /// </summary>
    internal static Task WriteAllBytesAsync(string path, byte[] content, CancellationToken cancellationToken, bool overwrite = true) =>
        WriteAsync(
            path,
            async (stream, token) => await stream.WriteAsync(content, token).ConfigureAwait(false),
            cancellationToken,
            overwrite);

    /// <summary>
    /// Lets <paramref name="write"/> write the content to a temporary file in the same folder, then moves it over
    /// <paramref name="path"/>. The folder is created when missing; the temporary file is removed on any failure,
    /// including cancellation.
    /// </summary>
    internal static async Task WriteAsync(string path, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken, bool overwrite = true)
    {
        var fullPath = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(folder);

        // Same folder as the target so the move is a rename on one volume.
        var temporaryPath = Path.Combine(folder, $"~veil-{Guid.NewGuid():N}.tmp");
        try
        {
            // Read and write, because the Open XML SDK wants to read back the stream it builds a package in. The stream is closed
            // before the move, so the file is complete and unlocked.
            var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize: 81920, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                await write(stream, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, fullPath, overwrite);
        }
        catch
        {
            TryDelete(temporaryPath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort: the original failure is the one worth reporting.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }
    }
}
