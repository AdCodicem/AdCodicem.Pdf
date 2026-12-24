namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Counts what is written into it and keeps none of it. Past <paramref name="most"/> bytes it refuses the write, so that
/// measuring a part costs no more than a bound says, whatever the part would come to.
/// </summary>
internal sealed class MeasuringStream(long most) : Stream
{
    /// <summary>Gets how many bytes were written, the write that was refused included.</summary>
    public long Written { get; private set; }

    /// <summary>Gets whether a write was refused.</summary>
    public bool Stopped => Written > most;

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    /// <exception cref="IOException">More than the most was written: <see cref="Stopped"/> is true.</exception>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Written += buffer.Length;

        if (Stopped)
        {
            throw new IOException("The part measured is longer than what is measured of it.");
        }
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();
}
