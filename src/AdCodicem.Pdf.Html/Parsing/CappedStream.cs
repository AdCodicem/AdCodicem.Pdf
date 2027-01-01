namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Reads a stream to its end, or to the most bytes its reader takes, where it ends for it.</summary>
/// <param name="stream">The stream, which its owner closes.</param>
/// <param name="limit">The most bytes read.</param>
internal sealed class CappedStream(Stream stream, int limit) : Stream
{
    private int _left = limit;

    /// <summary>Gets a value indicating whether the stream went on past the limit.</summary>
    public bool IsCut { get; private set; }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_left > 0 || buffer.IsEmpty)
        {
            var read = await stream.ReadAsync(buffer[..Math.Min(buffer.Length, _left)], cancellationToken).ConfigureAwait(false);
            _left -= read;
            return read;
        }

        // One byte more tells a stream that ends at the limit from one that goes on.
        IsCut = IsCut || await stream.ReadAsync(buffer[..1], cancellationToken).ConfigureAwait(false) > 0;
        return 0;
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("A document is read by asynchronous reads alone.");

    /// <inheritdoc/>
    public override void Flush() => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
