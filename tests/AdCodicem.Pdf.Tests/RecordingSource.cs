using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>A file read through another source, each read's range recorded: what an operation reads of a large file, counted.</summary>
internal sealed class RecordingSource(PdfFileSource inner) : PdfFileSource
{
    private readonly List<(long Start, long End)> _reads = [];

    /// <inheritdoc/>
    public override long Length => inner.Length;

    /// <summary>Gets the number of bytes read since the last <see cref="Reset"/>.</summary>
    public long BytesRead { get; private set; }

    /// <summary>Gets the furthest byte read since the last <see cref="Reset"/>, past its end; 0 when nothing was read.</summary>
    public long FurthestRead { get; private set; }

    /// <summary>Gets the ranges read since the last <see cref="Reset"/>, in the order they were read.</summary>
    public IReadOnlyList<(long Start, long End)> Reads => _reads;

    /// <summary>Forgets what was read.</summary>
    public void Reset()
    {
        _reads.Clear();
        BytesRead = 0;
        FurthestRead = 0;
    }

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        var count = inner.Read(offset, buffer);
        _reads.Add((offset, offset + count));
        BytesRead += count;
        FurthestRead = Math.Max(FurthestRead, offset + count);
        return count;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
