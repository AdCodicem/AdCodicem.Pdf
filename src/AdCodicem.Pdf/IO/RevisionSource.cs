using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// The bytes of one revision: a document's source, cut at the revision's end (<see cref="PdfRevision.Open"/>). It shares the
/// document's source without owning it, and reads nothing once the document is disposed of.
/// </summary>
internal sealed class RevisionSource(PdfDocument document, PdfFileSource inner, long end) : PdfFileSource
{
    /// <inheritdoc/>
    public override long Length => end;

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The document the revision is one of was disposed.</exception>
    public override int Read(long offset, Span<byte> buffer)
    {
        document.ThrowIfDisposed();

        // The reader asks for nothing past the length; a read is cut there all the same, so that no byte past the
        // revision's end is ever read.
        var count = (int)Math.Min(buffer.Length, Math.Max(0, end - offset));
        return count == 0 ? 0 : inner.Read(offset, buffer[..count]);
    }

    /// <summary>
    /// Gets the path of the file the document reads, if any: a view of a revision reads that file too, and a save refuses to
    /// replace it, as the document's own save does.
    /// </summary>
    internal override string? FilePath => inner.FilePath;

    /// <inheritdoc/>
    private protected override bool TryGetMemory(long offset, int length, out ReadOnlyMemory<byte> memory)
    {
        document.ThrowIfDisposed();
        return inner.TryLend(offset, length, out memory);
    }
}
