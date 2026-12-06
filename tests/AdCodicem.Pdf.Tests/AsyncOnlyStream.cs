namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A stream that refuses every synchronous read, as an ASP.NET Core request body does by default, and gives its bytes a few
/// at a time to asynchronous reads, seekable or not.
/// </summary>
internal sealed class AsyncOnlyStream : Stream
{
    private const int Chunk = 4096;
    private readonly byte[] _data;
    private readonly bool _seekable;
    private readonly CancellationTokenSource? _cancellation;
    private readonly int _cancelAtRead;
    private long _position;

    /// <param name="data">The bytes the stream gives.</param>
    /// <param name="seekable">Whether the stream can seek.</param>
    /// <param name="cancellation">What the stream cancels at its <paramref name="cancelAtRead"/>-th read, or null.</param>
    /// <param name="cancelAtRead">The asynchronous read, counted from 1, that cancels.</param>
    public AsyncOnlyStream(byte[] data, bool seekable, CancellationTokenSource? cancellation = null, int cancelAtRead = 0)
    {
        _data = data;
        _seekable = seekable;
        _cancellation = cancellation;
        _cancelAtRead = cancelAtRead;
    }

    /// <summary>Gets the asynchronous reads made so far.</summary>
    public int AsyncReads { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => _seekable;

    public override bool CanWrite => false;

    public override long Length => _seekable ? _data.Length : throw new NotSupportedException();

    public override long Position
    {
        get => _seekable ? _position : throw new NotSupportedException();
        set => _position = _seekable ? value : throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw Refused();

    public override int Read(Span<byte> buffer) => throw Refused();

    public override int ReadByte() => throw Refused();

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (++AsyncReads == _cancelAtRead)
        {
            _cancellation!.Cancel();
        }

        var count = (int)Math.Min(Math.Min(buffer.Length, Chunk), _data.Length - _position);
        _data.AsSpan((int)_position, count).CopyTo(buffer.Span);
        _position += count;
        return ValueTask.FromResult(count);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override long Seek(long offset, SeekOrigin origin) => _seekable
        ? Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            _ => _data.Length + offset,
        }
        : throw new NotSupportedException();

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private static InvalidOperationException Refused() =>
        new("Synchronous operations are disallowed. Call ReadAsync or set AllowSynchronousIO to true instead.");
}
