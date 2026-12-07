using System.Threading.Tasks.Sources;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// A stream that keeps nothing and completes none of its writes at once, as a network stream does — each
/// <c>WriteAsync</c> pending until <see cref="Run{T}"/> completes it, on the thread that runs the operation —, allocating
/// nothing itself, so that what an asynchronous save allocates when the stream makes it wait is measured alone and exactly
/// (#632): no thread pool, whose own queues and threads would add their noise.
/// </summary>
/// <remarks>
/// One write is pending at a time, which is what a save does: the pending write is a <see cref="ValueTask"/> over this
/// stream's own <see cref="ManualResetValueTaskSourceCore{TResult}"/>, whose continuation runs inline when it completes.
/// </remarks>
internal sealed class YieldingStream : Stream, IValueTaskSource
{
    private ManualResetValueTaskSourceCore<bool> _source;
    private bool _pending;
    private long _length;

    /// <summary>Gets the writes the stream made wait.</summary>
    public long Yields { get; private set; }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _length;

    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException();
    }

    /// <summary>Runs an operation that writes into this stream to its end, completing each write it waits for in turn.</summary>
    /// <param name="operation">The operation, started.</param>
    /// <returns>Its result.</returns>
    public T Run<T>(ValueTask<T> operation)
    {
        while (!operation.IsCompleted)
        {
            if (!_pending)
            {
                throw new InvalidOperationException("The operation waits for something other than this stream.");
            }

            _pending = false;
            _source.SetResult(true);
        }

        return operation.Result;
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _length += buffer.Length;
        Yields++;
        _source.Reset();
        _pending = true;
        return new ValueTask(this, _source.Version);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        throw new NotSupportedException("A save writes through WriteAsync(ReadOnlyMemory<byte>).");

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("An asynchronous save writes through WriteAsync alone.");

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    void IValueTaskSource.GetResult(short token) => _source.GetResult(token);

    ValueTaskSourceStatus IValueTaskSource.GetStatus(short token) => _source.GetStatus(token);

    void IValueTaskSource.OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags) =>
        _source.OnCompleted(continuation, state, token, flags);
}
