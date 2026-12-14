using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Veil.App.Services;

/// <summary>Starts the default program of a file and the file manager through the operating system shell.</summary>
public sealed partial class ShellService : IShellService
{
    private readonly ILogger<ShellService> _logger;

    /// <summary>Initializes the service.</summary>
    /// <param name="logger">Receives the kind of a failure; paths and messages are not logged.</param>
    public ShellService(ILogger<ShellService>? logger = null)
    {
        _logger = logger ?? NullLogger<ShellService>.Instance;
    }

    /// <inheritdoc />
    public bool OpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return File.Exists(path) && Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <inheritdoc />
    public bool ShowInFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            // The file is gone (moved or deleted): the folder is still the best thing to show.
            string? folder = Path.GetDirectoryName(path);
            return folder is not null && OpenFolder(folder);
        }

        if (OperatingSystem.IsWindows())
        {
            // The quotes are part of the argument that Explorer parses itself, so the string is passed as is.
            return Start(new ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{path}\"", UseShellExecute = false });
        }

        return Start(new ProcessStartInfo(Path.GetDirectoryName(path) ?? path) { UseShellExecute = true });
    }

    /// <inheritdoc />
    public bool OpenFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return Directory.Exists(folder) && Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }

    private bool Start(ProcessStartInfo info)
    {
        try
        {
            using Process? process = Process.Start(info);
            return process is not null || info.UseShellExecute;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or PlatformNotSupportedException or FileNotFoundException)
        {
            // Only the type is logged: the message can name the path.
            LogStartFailed(exception.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The shell could not start a program ({ExceptionType})")]
    private partial void LogStartFailed(string exceptionType);
}
