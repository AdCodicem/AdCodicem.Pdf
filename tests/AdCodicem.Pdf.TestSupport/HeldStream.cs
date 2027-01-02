namespace AdCodicem.Pdf.TestSupport;

/// <summary>A stream that keeps nothing of what it is given, and says what the process holds each time so much more was written.</summary>
/// <param name="places">How much is written when it is asked, each more than the one before.</param>
public sealed class HeldStream(params long[] places) : Stream
{
    private readonly List<long> _held = [];
    private long _written;

    /// <summary>Gets what was held at each place reached, in bytes.</summary>
    public IReadOnlyList<long> Held => _held;

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <summary>Gets how much was written.</summary>
    public override long Length => _written;

    /// <inheritdoc/>
    public override long Position
    {
        get => _written;
        set => throw new NotSupportedException();
    }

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

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Add(count);

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer) => Add(buffer.Length);

    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Add(buffer.Length);

        return ValueTask.CompletedTask;
    }

    private void Add(int count)
    {
        _written += count;

        while (_held.Count < places.Length && _written >= places[_held.Count])
        {
            _held.Add(GC.GetTotalMemory(forceFullCollection: true));
        }
    }
}
