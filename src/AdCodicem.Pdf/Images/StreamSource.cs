using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// A seekable stream read where it is, never copied into memory, which this source owns: an image of any size costs its
/// headers. Like the document over it, it serves one thread at a time.
/// </summary>
internal sealed class StreamSource(Stream stream) : PdfFileSource
{
    /// <inheritdoc/>
    public override long Length { get; } = stream.Length;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        stream.Position = offset;
        return stream.Read(buffer);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stream.Dispose();
        }

        base.Dispose(disposing);
    }
}
