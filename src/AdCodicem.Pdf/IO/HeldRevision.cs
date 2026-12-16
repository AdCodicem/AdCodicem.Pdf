namespace AdCodicem.Pdf.IO;

/// <summary>
/// The bytes a revision's writer holds, finished and not yet given to the stream, read as a file: what the write guard reads
/// after the document's own (<see cref="UpdatedSource"/>), without copying them out of memory or out of the temporary file
/// that holds what memory does not (#932).
/// </summary>
/// <param name="output">The writer's output, which this source does not own, read until the revision is committed.</param>
internal sealed class HeldRevision(PdfOutputBuffer output) : PdfFileSource
{
    /// <inheritdoc/>
    public override long Length => output.HeldLength;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        return output.ReadHeld(offset, buffer);
    }
}
