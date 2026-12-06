namespace AdCodicem.Pdf.IO;

/// <summary>
/// The data of the stream a <see cref="PdfWriter"/> has open: a write-only stream that hands each byte to the writer's
/// output and counts them, for the <c>/Length</c> the writer gives the stream once it ends.
/// </summary>
/// <remarks>
/// A compressing stream wraps it when the writer compresses on the fly. It is the writer's to end
/// (<see cref="PdfWriter.EndStream"/>): disposing of it closes nothing, so that a caller's <c>using</c> cannot end a
/// stream the writer does not know is complete.
/// </remarks>
internal sealed class PdfStreamBody : Stream
{
    private readonly PdfOutputBuffer _output;
    private bool _ended;
    private bool _abandoned;

    /// <summary>Initializes the data of a stream written into <paramref name="output"/>.</summary>
    public PdfStreamBody(PdfOutputBuffer output) => _output = output;

    /// <summary>Gets how many bytes were written.</summary>
    public long Count { get; private set; }

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => !_ended;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException("The data of a stream being written has no length yet.");

    /// <inheritdoc/>
    public override long Position
    {
        get => Count;
        set => throw new NotSupportedException("The data of a stream being written is written forward only.");
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_abandoned)
        {
            return;
        }

        ObjectDisposedException.ThrowIf(_ended, this);
        _output.Write(buffer);
        Count += buffer.Length;
    }

    /// <inheritdoc/>
    public override void WriteByte(byte value) => Write([value]);

    /// <inheritdoc/>
    public override void Flush()
    {
        // The writer's output flushes a full buffer at a time; the data's bytes are there already.
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The data of a stream being written does not read.");

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("The data of a stream being written is written forward only.");

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException("The data of a stream being written is written forward only.");

    /// <summary>Stops taking bytes: the writer ended the stream.</summary>
    internal void End() => _ended = true;

    /// <summary>
    /// Drops every byte from now on, without writing it: the writer is disposed of with the stream open, and the compressor
    /// over it flushes what it held as it is released.
    /// </summary>
    internal void Abandon() => _abandoned = _ended = true;
}
