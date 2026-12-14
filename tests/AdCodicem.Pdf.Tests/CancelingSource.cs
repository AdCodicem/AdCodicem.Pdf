using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A source in memory that cancels a token at its <c>n</c>-th read, so that the next check the reader or the validator makes
/// throws: an operation canceled at any point its reads reach.
/// </summary>
internal sealed class CancelingSource : PdfFileSource
{
    private readonly PdfFileSource _inner;
    private readonly CancellationTokenSource _cancellation;
    private readonly long _cancelAt;
    private bool _canceled;
    private long _bytes;
    private long _bytesAtCancel;

    /// <param name="data">The file.</param>
    /// <param name="cancellation">What the source cancels.</param>
    /// <param name="cancelAt">The read, counted from 1, that cancels it; 0 for none.</param>
    public CancelingSource(byte[] data, CancellationTokenSource cancellation, long cancelAt)
    {
        _inner = FromMemory(data);
        _cancellation = cancellation;
        _cancelAt = cancelAt;
    }

    /// <summary>Gets the reads made so far.</summary>
    public long Reads { get; private set; }

    /// <summary>Gets a value indicating whether the source was disposed of.</summary>
    public bool Disposed { get; private set; }

    /// <summary>Gets or sets the read that cancels next, counted from the reads made so far; 0 for none.</summary>
    public long CancelAtRead { get; set; }

    /// <summary>
    /// Gets or sets the read at which the source throws an <see cref="OperationCanceledException"/> of its own, as a source
    /// bound to a token of the caller's would; 0 for none.
    /// </summary>
    public long ThrowAtRead { get; set; }

    /// <summary>
    /// Gets or sets a byte of the file whose read cancels the token, so that what the reader reads at one object
    /// cancels it whatever reads came before; -1 for none.
    /// </summary>
    public long CancelAtByte { get; set; } = -1;

    /// <summary>Gets or sets a byte of the file whose read throws as <see cref="ThrowAtRead"/> does; -1 for none.</summary>
    public long ThrowAtByte { get; set; } = -1;

    /// <summary>Gets the bytes read after the read that first canceled the token; 0 before it.</summary>
    public long BytesSinceCancel => _canceled ? _bytes - _bytesAtCancel : 0;

    public override long Length => _inner.Length;

    public override int Read(long offset, Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(Disposed, this);
        Reads++;

        if (Reads == ThrowAtRead || Covers(offset, buffer.Length, ThrowAtByte))
        {
            throw new OperationCanceledException("The source's own token was canceled.");
        }

        var cancels = Reads == _cancelAt || Reads == CancelAtRead || Covers(offset, buffer.Length, CancelAtByte);

        if (cancels)
        {
            _cancellation.Cancel();
        }

        var read = _inner.Read(offset, buffer);
        _bytes += read;

        if (cancels && !_canceled)
        {
            _canceled = true;
            _bytesAtCancel = _bytes;
        }

        return read;
    }

    private static bool Covers(long offset, int length, long position) => position >= offset && position < offset + length;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Disposed = true;
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
