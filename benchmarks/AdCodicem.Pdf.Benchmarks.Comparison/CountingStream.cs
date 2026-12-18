namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// The output every library writes to: it keeps no byte and counts them, so that no library's figures carry the buffer of
/// a <see cref="MemoryStream"/> growing to the output's size, and the size written is known to compare.
/// </summary>
/// <remarks>
/// It reports its <see cref="Position"/>, which some writers read to record their offsets, and refuses to seek: none of
/// the libraries measured goes back over what it wrote.
/// </remarks>
internal sealed class CountingStream : Stream
{
    private long _written;

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => Position;

    public override long Position
    {
        get => _written;
        set => throw new NotSupportedException("The counting stream does not seek.");
    }

    public override void Write(byte[] buffer, int offset, int count) => _written += count;

    public override void Write(ReadOnlySpan<byte> buffer) => _written += buffer.Length;

    public override void WriteByte(byte value) => _written++;

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The counting stream does not read.");

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("The counting stream does not seek.");

    public override void SetLength(long value) => throw new NotSupportedException("The counting stream does not seek.");
}
