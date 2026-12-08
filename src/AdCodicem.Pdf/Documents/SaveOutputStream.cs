namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The caller's stream, as an asynchronous save writes into it: while a write or a flush it gives has not completed, the
/// save waits — its task pending, the caller running — and the document refuses a read (<see cref="PdfDocument.BeginSaveWait"/>).
/// </summary>
/// <remarks>
/// It marks the wait itself, not the save's own execution: what the save reads between its writes is the save's whatever the
/// execution context carries, a flow the caller suppressed included. A write that completes at once marks nothing and
/// allocates nothing.
/// </remarks>
internal sealed class SaveOutputStream(Stream inner, PdfDocument document) : Stream
{
    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => inner.CanWrite;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Flush() => inner.Flush();

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        var flush = inner.FlushAsync(cancellationToken);
        return flush.IsCompleted ? flush : Waiting(new ValueTask(flush)).AsTask();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer) => inner.Write(buffer);

    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var write = inner.WriteAsync(buffer, cancellationToken);
        return write.IsCompleted ? write : Waiting(write);
    }

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <summary>Awaits a write or a flush that did not complete at once, the document refusing reads meanwhile.</summary>
    private async ValueTask Waiting(ValueTask pending)
    {
        document.BeginSaveWait();

        try
        {
            await pending.ConfigureAwait(false);
        }
        finally
        {
            document.EndSaveWait();
        }
    }
}
