using System.IO.Compression;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes each part as an entry of a zip archive, stored as it is where the output seeks: a PDF's streams are compressed
/// already. Where it does not, an entry's length follows its data, and a reader that takes the archive as it comes finds the
/// end of a deflated entry alone: Java's refuses a stored one. The archive's directory is written once every part is, so that one cut short is no archive.
/// </summary>
internal sealed class ZipSplitTarget : SplitTarget
{
    /// <summary>The date of every entry, the first a zip archive can give: the clock would change the bytes from a run to the next.</summary>
    private static readonly DateTimeOffset Date = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The archive's path, and the temporary one it is written at; empty for a stream of the caller's.</summary>
    private readonly string _path = string.Empty;
    private readonly string _temporary = string.Empty;
    private readonly bool _overwrite;
    private Stream? _output;
    private ZipArchive? _archive;

    public ZipSplitTarget(ZipFilePlace place, PdfDocument document, string parameter)
    {
        _path = Path.GetFullPath(place.Path);
        _overwrite = place.Overwrite;
        OutputPaths.RefuseNoFile(_path, parameter);
        Free(_path, _overwrite, document, parameter);
        _temporary = Temporary(Path.GetDirectoryName(_path) ?? ".");
    }

    public ZipSplitTarget(Stream stream) => _output = stream;

    /// <inheritdoc/>
    public override async ValueTask<Stream> OpenAsync(PdfSplitPart part, bool async, CancellationToken cancellationToken)
    {
        _output ??= Create(_temporary, async);
        _archive ??= new ZipArchive(_output, ZipArchiveMode.Create, leaveOpen: true);
        var entry = _archive.CreateEntry(part.FileName, _output.CanSeek ? CompressionLevel.NoCompression : CompressionLevel.Fastest);
        entry.LastWriteTime = Date;
        return async ? await entry.OpenAsync(cancellationToken).ConfigureAwait(false) : entry.Open();
    }

    /// <inheritdoc/>
    public override ValueTask CompleteAsync(PdfSplitPart part, Stream stream, bool async) => Close(stream, async);

    /// <summary>Leaves the entry as it is: closing it, or the archive, would write what makes the archive read as whole.</summary>
    public override ValueTask AbandonAsync(Stream stream, bool async) => default;

    /// <inheritdoc/>
    public override async ValueTask FinishAsync(bool async)
    {
        if (async)
        {
            await _archive!.DisposeAsync().ConfigureAwait(false);
        }
        else
        {
            _archive!.Dispose();
        }

        if (_path.Length > 0)
        {
            await Close(_output!, async).ConfigureAwait(false);
            File.Move(_temporary, _path, _overwrite);
        }
    }

    /// <inheritdoc/>
    public override async ValueTask CloseAsync(bool async)
    {
        // A stream of the caller's is left open; the temporary file is gone where the archive took its own name.
        if (_path.Length > 0 && _output is not null)
        {
            try
            {
                await Close(_output, async).ConfigureAwait(false);
            }
            finally
            {
                Delete(_temporary);
            }
        }
    }
}
