namespace AdCodicem.Pdf.IO;

/// <summary>
/// A file followed by a revision not yet written: what an incremental update will have written once committed, read without
/// copying either, so that the write guard reads the file as the update leaves it (M04 slice 9, #738).
/// </summary>
/// <param name="file">The document's source, which this source does not own.</param>
/// <param name="revision">The revision's bytes, appended after the file's.</param>
internal sealed class UpdatedSource(PdfFileSource file, ReadOnlyMemory<byte> revision) : PdfFileSource
{
    private readonly long _fileLength = file.Length;

    /// <inheritdoc/>
    public override long Length => _fileLength + revision.Length;

    /// <inheritdoc/>
    internal override string? FilePath => file.FilePath;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        var read = 0;

        // The file's part first, read until it gives nothing more; then the revision's, from memory.
        while (read < buffer.Length && offset + read < _fileLength)
        {
            var count = file.Read(offset + read, buffer.Slice(read, (int)Math.Min(buffer.Length - read, _fileLength - offset - read)));

            if (count <= 0)
            {
                return read;
            }

            read += count;
        }

        if (read < buffer.Length && offset + read >= _fileLength)
        {
            var at = offset + read - _fileLength;

            if (at < revision.Length)
            {
                var count = (int)Math.Min(buffer.Length - read, revision.Length - at);
                revision.Span.Slice((int)at, count).CopyTo(buffer[read..]);
                read += count;
            }
        }

        return read;
    }
}
