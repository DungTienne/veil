using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Veil.Core.Documents;
using Veil.Core.Model;

namespace Veil.App.Tests.ViewModels.CleanFiles;

/// <summary>
/// A document handler for tests, standing in for the Word handler. It never reads the file: what it finds, and whether it
/// waits or fails, is set per file name, so the tests control the scan with signals instead of timing.
/// </summary>
internal sealed class ScriptedDocxHandler : IDocumentHandler
{
    private readonly ConcurrentDictionary<string, Script> _scripts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<string> _opened = new();

    /// <inheritdoc />
    public DocumentType Type => DocumentType.Docx;

    /// <summary>Gets the names of the files that were opened, in the order they were opened (a file opened twice is listed twice).</summary>
    public IReadOnlyList<string> Opened => [.. _opened];

    /// <summary>Sets what a file contains: that many phone numbers and email addresses (fake values).</summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="phones">Phone numbers in the file.</param>
    /// <param name="emails">Email addresses in the file.</param>
    public void SetContent(string fileName, int phones, int emails)
    {
        Script script = Get(fileName);
        script.Phones = phones;
        script.Emails = emails;
    }

    /// <summary>Makes opening a file fail with an expected error (for example a password).</summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="code">The error the read reports.</param>
    public void Fail(string fileName, FileErrorCode code) => Get(fileName).Failure = code;

    /// <summary>Makes a file wait, after it was opened, until <see cref="Gate.Release"/> is called.</summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The gate: wait for <see cref="Gate.Started"/> to know the file is being scanned.</returns>
    public Gate Block(string fileName)
    {
        Script script = Get(fileName);
        script.Gate = new Gate();
        return script.Gate;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<TextSegment> ExtractAsync(DocumentSource source, [EnumeratorCancellation] CancellationToken ct)
    {
        string fileName = Path.GetFileName(source.FilePath)!;
        Script script = Get(fileName);
        _opened.Enqueue(fileName);
        script.Gate?.SignalStarted();
        if (script.Gate is { } gate)
        {
            await gate.WaitReleasedAsync(ct);
        }

        if (script.Failure is { } code)
        {
            throw new DocumentReadException(code, "Scripted failure.");
        }

        int index = 0;
        for (int i = 0; i < script.Phones; i++)
        {
            yield return Segment(source, index++, $"Gọi 09123456{i:D2} nhé");
        }

        for (int i = 0; i < script.Emails; i++)
        {
            yield return Segment(source, index++, $"Mail user{i}@example.com nhé");
        }
    }

    /// <inheritdoc />
    public Task ApplyAsync(DocumentSource source, Stream output, IReadOnlyList<TextEdit> edits, CancellationToken ct) =>
        throw new NotSupportedException("The scan tests never write.");

    private static TextSegment Segment(DocumentSource source, int index, string text) =>
        new(new TextLocation(source.DocumentId, index), text);

    private Script Get(string fileName) => _scripts.GetOrAdd(fileName, _ => new Script());

    /// <summary>A file that waits to be released.</summary>
    internal sealed class Gate
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets a task that completes when the file has been opened and is waiting.</summary>
        public Task Started => _started.Task;

        /// <summary>Lets the file go on (also for later scans of the same file).</summary>
        public void Release() => _released.TrySetResult();

        internal void SignalStarted() => _started.TrySetResult();

        internal Task WaitReleasedAsync(CancellationToken ct) => _released.Task.WaitAsync(ct);
    }

    private sealed class Script
    {
        public int Phones { get; set; } = 1;

        public int Emails { get; set; }

        public FileErrorCode? Failure { get; set; }

        public Gate? Gate { get; set; }
    }
}
