using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>A source in memory that counts the bytes read from it.</summary>
internal sealed class CountingSource : PdfFileSource
{
    private readonly PdfFileSource _inner;

    public CountingSource(byte[] data) => _inner = FromMemory(data);

    public long BytesRead { get; private set; }

    /// <summary>Gets or sets an offset whose reads <see cref="WatchedReads"/> counts: none while negative.</summary>
    public long Watched { get; set; } = -1;

    /// <summary>Gets how many reads covered <see cref="Watched"/>.</summary>
    public int WatchedReads { get; private set; }

    public override long Length => _inner.Length;

    public override int Read(long offset, Span<byte> buffer)
    {
        var read = _inner.Read(offset, buffer);
        BytesRead += read;

        if (Watched >= offset && Watched < offset + read)
        {
            WatchedReads++;
        }
        return read;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
