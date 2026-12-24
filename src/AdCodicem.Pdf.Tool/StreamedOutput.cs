namespace AdCodicem.Pdf.Cli;

/// <summary>
/// A pipe, a device or a descriptor, written into as the document is made: a failure halfway leaves its reader with the start of a
/// document, which only the exit code tells.
/// </summary>
internal sealed class StreamedOutput(string output, Stream stream) : OutputFile(output)
{
    /// <inheritdoc/>
    public override string TemporaryDirectory => Path.GetTempPath();

    /// <inheritdoc/>
    public override TResult Write<TResult>(Func<string, TResult> toPath, Func<Stream, TResult> toStream) => Write(toStream);

    /// <inheritdoc/>
    public override void Commit()
    {
        // .NET writes a file at the place it counts itself: asked for the handle, it moves the descriptor there, so that what
        // the shell runs next on it writes after the document.
        if (stream is FileStream file)
        {
            _ = file.SafeFileHandle;
        }
    }

    /// <inheritdoc/>
    public override void Dispose() => stream.Dispose();

    /// <inheritdoc/>
    protected override Stream Open() => new Counted(stream);

    /// <summary>Counts what is written, the length a pipe does not tell, and leaves the stream under it open.</summary>
    private sealed class Counted(Stream stream) : Stream
    {
        private long _length;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position
        {
            get => _length;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            stream.Write(buffer);
            _length += buffer.Length;
        }

        public override void Flush() => stream.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
