namespace Veil.Core.Pipeline;

/// <summary>
/// A gate that workers pass between units of work. While it is paused they wait; <see cref="Resume"/> lets them go on.
/// Thread-safe; one gate can serve every worker of a batch.
/// </summary>
public sealed class PauseGate
{
    private readonly Lock _lock = new();

    // Non-null while paused; completed (and replaced by null) on resume.
    private TaskCompletionSource? _resumeSource;

    /// <summary>True while the gate is paused.</summary>
    public bool IsPaused => Volatile.Read(ref _resumeSource) is not null;

    /// <summary>Makes <see cref="WaitAsync"/> wait until <see cref="Resume"/> is called. Does nothing when already paused.</summary>
    public void Pause()
    {
        lock (_lock)
        {
            // Continuations run on the thread pool so Resume never runs a worker's code inside the caller's thread.
            _resumeSource ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Releases every waiting worker. Does nothing when the gate is not paused.</summary>
    public void Resume()
    {
        TaskCompletionSource? source;
        lock (_lock)
        {
            source = _resumeSource;
            _resumeSource = null;
        }

        source?.TrySetResult();
    }

    /// <summary>Completes at once when the gate is not paused, otherwise when it is resumed.</summary>
    /// <param name="ct">Stops the wait while paused.</param>
    /// <exception cref="OperationCanceledException">The token was cancelled while the gate was paused.</exception>
    public Task WaitAsync(CancellationToken ct = default)
    {
        TaskCompletionSource? source = Volatile.Read(ref _resumeSource);
        return source is null ? Task.CompletedTask : source.Task.WaitAsync(ct);
    }
}
