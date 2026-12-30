using System.Diagnostics;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>Saving a document — written anew, its objects renumbered, or as an update of its file — into a stream or a file.</summary>
public sealed partial class PdfDocument
{
    /// <inheritdoc/>
    public PdfSaveResult Save(
        Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        SaveUnder(output, options, new OperationMonitor(progress, cancellationToken));

    /// <inheritdoc/>
    public ValueTask<PdfSaveResult> SaveAsync(
        Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        SaveUnderAsync(output, options, new OperationMonitor(progress, cancellationToken), cancellationToken);

    /// <summary>
    /// Writes the document into <paramref name="output"/> synchronously, under a monitor already made: the tests cancel at
    /// each of its checks in turn.
    /// </summary>
    internal PdfSaveResult SaveUnder(Stream output, PdfSaveOptions? options, OperationMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();
        ThrowIfSourceDisposed();

        // Refused before the index is settled, which may rebuild it, and before the catalog is read.
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }
        var task = DocumentRewriter.Rewrite(this, output, options ?? PdfSaveOptions.Default, monitor, async: false, default);

        // A synchronous save awaits nothing: its task is complete, its result or its exception there to take.
        Debug.Assert(task.IsCompleted, "A synchronous save completes before it returns.");
        return task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Writes the document into <paramref name="output"/> through its <c>WriteAsync</c> alone, under a monitor already made.
    /// </summary>
    internal ValueTask<PdfSaveResult> SaveUnderAsync(Stream output, PdfSaveOptions? options, OperationMonitor monitor, CancellationToken cancellationToken)
    {
        // Refused at the call, not when the task is awaited.
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();
        ThrowIfSourceDisposed();

        // Refused before the index is settled, which may rebuild it, and before the catalog is read.
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }
        return DocumentRewriter.Rewrite(this, output, options ?? PdfSaveOptions.Default, monitor, async: true, cancellationToken);
    }

    /// <inheritdoc/>
    public PdfSaveResult Save(
        string path, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        SaveUnder(path, options, new OperationMonitor(progress, cancellationToken));

    /// <summary>Writes the document into the file at <paramref name="path"/>, under a monitor already made.</summary>
    internal PdfSaveResult SaveUnder(string path, PdfSaveOptions? options, OperationMonitor monitor)
    {
        var temporary = TemporaryBeside(path, out var target);
        var task = SaveToFile(temporary, target, options, monitor, async: false, default);
        Debug.Assert(task.IsCompleted, "A synchronous save completes before it returns.");
        return task.GetAwaiter().GetResult();
    }

    /// <inheritdoc/>
    public ValueTask<PdfSaveResult> SaveAsync(
        string path, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Refused at the call, not when the task is awaited.
        var temporary = TemporaryBeside(path, out var target);
        return SaveToFile(temporary, target, options, new OperationMonitor(progress, cancellationToken), async: true, cancellationToken);
    }

    /// <summary>
    /// Refuses a path a save cannot write — empty, or the file the document reads —, and a save that cannot start, before any
    /// file is made; names the temporary file beside the target that the save writes first.
    /// </summary>
    private string TemporaryBeside(string path, out string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfDisposed();
        ThrowIfBusy(SaveOperation);

        target = Path.GetFullPath(path);

        if (Source.FilePath is { } source && NamesSameFile(source, target))
        {
            throw new ArgumentException("The path names the file the document reads, which it holds open until it is disposed: Windows refuses to replace a file open for reading, once the whole save is written, and elsewhere the document would read on from a file that no longer has a name. Save to another file, and move it into place once the document is disposed.", nameof(path));
        }

        foreach (var inserted in _changes?.Sources() ?? [])
        {
            if (inserted.Source.FilePath is { } read && NamesSameFile(read, target))
            {
                throw new ArgumentException("The path names the file of a document whose pages were inserted into this one, or drawn on it, which the save reads their content from: save to another file.", nameof(path));
            }
        }

        OutputPaths.RefuseNoFile(target, nameof(path));

        // A name of its own length, whatever the target's: a target whose name nears the file system's bound still saves.
        return Path.Combine(Path.GetDirectoryName(target) ?? ".", $".{Guid.NewGuid():N}.tmp");
    }

    /// <summary>
    /// Tells whether <paramref name="target"/>, a full path, names a file the document is read from: its own, or one of a document
    /// whose pages were inserted into it.
    /// </summary>
    internal bool Reads(string target) =>
        (Source.FilePath is { } source && NamesSameFile(source, target))
        || (_changes?.Sources() ?? []).Any(inserted => inserted.Source.FilePath is { } read && NamesSameFile(read, target));

    /// <summary>
    /// Writes the document into <paramref name="temporary"/>, then moves it to <paramref name="target"/>; deletes it on a
    /// failure or a cancellation.
    /// </summary>
    private async ValueTask<PdfSaveResult> SaveToFile(
        string temporary, string target, PdfSaveOptions? options, OperationMonitor monitor, bool async, CancellationToken cancellationToken)
    {
        try
        {
            PdfSaveResult result;

            // The file is not buffered: the save gives it 64 KB at a time.
            var fileOptions = async ? FileOptions.SequentialScan | FileOptions.Asynchronous : FileOptions.SequentialScan;
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, fileOptions);

            // An incremental update's revision past its limit is held beside the target, where the output is written first.
            options ??= PdfSaveOptions.Default;
            options = options.TemporaryDirectory is null ? options with { TemporaryDirectory = Path.GetDirectoryName(temporary) } : options;

            try
            {
                result = async
                    ? await SaveUnderAsync(output, options, monitor, cancellationToken).ConfigureAwait(false)
                    : SaveUnder(output, options, monitor);
            }
            finally
            {
                // Synchronous, the file is closed so, so that the save awaits nothing.
                if (async)
                {
                    await output.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    output.Dispose();
                }
            }

            File.Move(temporary, target, overwrite: true);
            return result;
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A file another process holds — an indexer, an antivirus — stays, under its temporary name: what the
                // caller must see is why the save failed, or that it was canceled, not why the cleanup did.
            }

            throw;
        }
    }

    /// <summary>
    /// Gets a value indicating whether <paramref name="target"/> names the file at <paramref name="source"/>, both full paths:
    /// spelled alike, or, both there, by case alone otherwise — unless a directory lists both spellings of a name where they
    /// first differ, as two entries, which a volume that tells case apart does: asked of the file system, not guessed by OS.
    /// A link, a short name, another normalization of a name or another prefix of a path is not seen.
    /// </summary>
    internal static bool NamesSameFile(string source, string target)
    {
        if (string.Equals(source, target, StringComparison.Ordinal))
        {
            return true;
        }

        // A file only one spelling finds — the target not there, or the source gone since it was opened — is not the source.
        if (!string.Equals(source, target, StringComparison.OrdinalIgnoreCase) || !File.Exists(source) || !File.Exists(target))
        {
            return false;
        }

        try
        {
            // The root is passed over: no volume or server name tells case apart. Each name that differs by case is looked for
            // in the directory the names before it lead to, spelled as the target spells them, which is there.
            var start = Path.GetPathRoot(target.AsSpan()).Length;

            while (start < target.Length)
            {
                var length = target.AsSpan(start).IndexOf(Path.DirectorySeparatorChar);
                length = length < 0 ? target.Length - start : length;

                if (!target.AsSpan(start, length).SequenceEqual(source.AsSpan(start, length))
                    && ListsBoth(target[..start], target.Substring(start, length), source.Substring(start, length)))
                {
                    return false;
                }

                start += length + 1;
            }
        }
        catch (Exception unlisted) when (unlisted is IOException or UnauthorizedAccessException)
        {
            // A directory that cannot be listed, or changed meanwhile: not shown to hold two files, the path is refused, which
            // costs the caller another name at worst.
        }

        return true;
    }

    /// <summary>
    /// Gets a value indicating whether <paramref name="directory"/> lists an entry spelled as <paramref name="one"/> and another
    /// spelled as <paramref name="other"/>.
    /// </summary>
    /// <remarks>
    /// Every entry is listed and compared here, not matched by a pattern, whose syntax a name may hold. It runs only for two
    /// paths that differ by case alone, each there, which a save rarely meets.
    /// </remarks>
    private static bool ListsBoth(string directory, string one, string other)
    {
        var foundOne = false;
        var foundOther = false;

        foreach (var entry in Directory.EnumerateFileSystemEntries(directory, "*", EveryEntry))
        {
            var name = Path.GetFileName(entry.AsSpan());
            foundOne |= name.SequenceEqual(one);
            foundOther |= name.SequenceEqual(other);
        }

        return foundOne && foundOther;
    }

    /// <summary>Lists every entry of a directory, hidden and system ones included, and throws where it cannot be listed.</summary>
    private static readonly EnumerationOptions EveryEntry = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
    };
}
