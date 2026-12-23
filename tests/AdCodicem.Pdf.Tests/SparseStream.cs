namespace AdCodicem.Pdf.Tests;

/// <summary>A few bytes, then zeros up to a length no test holds: a stream left open whatever its reader does.</summary>
internal sealed class SparseStream(byte[] start, long length) : Stream
{
    public long BytesRead { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position { get; set; }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var count = (int)Math.Min(buffer.Length, length - Position);
        buffer[..count].Clear();

        if (Position < start.Length)
        {
            var from = start.AsSpan((int)Position);
            from[..Math.Min(from.Length, count)].CopyTo(buffer);
        }

        Position += count;
        BytesRead += count;
        return count;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void Flush() => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
