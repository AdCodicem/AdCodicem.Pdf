namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// A stream that refuses every synchronous write and flush, as an ASP.NET Core response body does by default, keeps what
/// its asynchronous writes give, and records the largest of them.
/// </summary>
public sealed class AsyncOnlyWriteStream : Stream
{
    private readonly MemoryStream _written = new();
    private readonly bool _yields;

    /// <param name="yields">Whether each asynchronous write completes later, the save going on after it on another thread.</param>
    public AsyncOnlyWriteStream(bool yields = false) => _yields = yields;

    /// <summary>Gets the asynchronous writes made so far.</summary>
    public int AsyncWrites { get; private set; }

    /// <summary>Gets the length of each asynchronous write, in order.</summary>
    public List<int> WriteLengths { get; } = [];

    /// <summary>Gets the bytes the largest asynchronous write gave.</summary>
    public int LargestWrite { get; private set; }

    /// <summary>Gets the bytes written.</summary>
    public byte[] Written => _written.ToArray();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count) => throw Refused();

    public override void Write(ReadOnlySpan<byte> buffer) => throw Refused();

    public override void WriteByte(byte value) => throw Refused();

    public override void Flush() => throw Refused();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AsyncWrites++;
        WriteLengths.Add(buffer.Length);
        LargestWrite = Math.Max(LargestWrite, buffer.Length);
        _written.Write(buffer.Span);
        return _yields ? Later() : ValueTask.CompletedTask;

        static async ValueTask Later() => await Task.Yield();
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _written.Dispose();
        }

        base.Dispose(disposing);
    }

    private static InvalidOperationException Refused() =>
        new("Synchronous operations are disallowed. Call WriteAsync or set AllowSynchronousIO to true instead.");
}
