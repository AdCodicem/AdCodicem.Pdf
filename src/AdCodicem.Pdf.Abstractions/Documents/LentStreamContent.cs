namespace AdCodicem.Pdf.Documents;

/// <summary>The reads of a stream the caller gave an attachment (<see cref="PdfAttachmentSpec(string, Stream)"/>).</summary>
/// <param name="stream">The caller's stream, which reads.</param>
internal sealed class LentStreamContent(Stream stream)
{
    /// <summary>Where the stream stood when given; null for a stream that does not seek.</summary>
    private readonly long? _start = stream.CanSeek ? stream.Position : null;

    private bool _opened;

    /// <summary>Gives the caller's stream, from where it stood when given, behind a view whose disposal leaves it open.</summary>
    /// <exception cref="InvalidOperationException">
    /// The stream no longer reads, disposed of or closed; or it was read already, and does not seek back.
    /// </exception>
    public Stream Open()
    {
        if (!stream.CanRead)
        {
            throw new InvalidOperationException(
                "The attachment's stream no longer reads: it was disposed of, or closed, before the document was done with it. Keep it open until the document's last save has ended.");
        }

        if (_start is { } start)
        {
            stream.Position = start;
        }
        else if (_opened)
        {
            throw new InvalidOperationException(
                "The attachment's stream was read already, by a save or a read of the attachment, and does not seek back to where it began: a stream that does not seek is read once. Give the attachment a Func<Stream>, which opens its bytes for each read, to save the document more than once.");
        }

        _opened = true;
        return new View(stream);
    }

    /// <summary>The caller's stream, read forward: disposing of the view leaves it open.</summary>
    private sealed class View(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => inner.Read(buffer);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
