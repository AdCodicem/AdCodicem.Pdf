namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A stream that keeps nothing, and measures the retained heap at the first write that takes the output past each of
/// <c>percents</c> of <c>total</c> — by default 10 % and 50 %, and the write that ends it: inside the save, whatever it
/// holds still held.
/// </summary>
internal sealed class CheckpointStream(long total, int[]? percents = null) : Stream
{
    private readonly int[] _percents = percents ?? [10, 50, 100];
    private long _written;

    public List<long> Checkpoints { get; } = [];

    /// <summary>Gives the heap the process retains, after collecting what it no longer reaches.</summary>
    public static long Retained()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return GC.GetTotalMemory(forceFullCollection: true);
    }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _written;

    public override long Position
    {
        get => _written;
        set => throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _written += buffer.Length;

        while (Checkpoints.Count < _percents.Length && _written * 100 >= total * _percents[Checkpoints.Count])
        {
            Checkpoints.Add(Retained());
        }
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
