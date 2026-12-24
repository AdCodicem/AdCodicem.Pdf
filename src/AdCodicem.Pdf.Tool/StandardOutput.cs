namespace AdCodicem.Pdf.Cli;

/// <summary>
/// The standard output as a verb writes it: a write the system refuses — a full disk it is redirected to, a descriptor opened to be read — ends the run as any
/// output that cannot be written; so does one too long for its file system, which .NET on Linux tells by an ArgumentOutOfRangeException. What is written after that, as writers are flushed on the way out, is dropped.
/// </summary>
internal sealed class StandardOutput(Stream stream) : Stream
{
    private bool _failed;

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
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_failed)
        {
            return;
        }

        try
        {
            stream.Write(buffer);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            throw Failure(exception);
        }
    }

    /// <inheritdoc/>
    public override void Flush()
    {
        if (_failed)
        {
            return;
        }

        try
        {
            stream.Flush();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            throw Failure(exception);
        }
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    private ToolOutputException Failure(Exception exception)
    {
        _failed = true;
        return new ToolOutputException($"The standard output cannot be written: {exception.WithoutParameter()}", exception);
    }
}
