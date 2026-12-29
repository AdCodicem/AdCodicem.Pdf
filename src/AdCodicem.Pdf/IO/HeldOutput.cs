using System.Buffers;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// What a document under way writes, held until its caller gives it to the stream, synchronously or not: a generated document learns
/// which of the two at each page.
/// </summary>
/// <remarks>
/// A synchronous call has what it writes pass straight through, once what was held is given, and what is written after it too; before the
/// first of them, and from an asynchronous one on, what is written is held. The buffer grows to the largest it held.
/// </remarks>
internal sealed class HeldOutput(Stream output) : Stream
{
    private ArrayBufferWriter<byte> _held = new();
    private readonly Stream _output = output;
    private bool _passes;

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    /// <summary>Gives the stream what is held, and what is written until <see cref="Hold"/>.</summary>
    public void Pass()
    {
        // A stream that takes asynchronous writes only refuses an empty one too, before anything is due to it.
        if (_held.WrittenCount > 0)
        {
            _output.Write(_held.WrittenSpan);
            _held.ResetWrittenCount();
        }

        _passes = true;
    }

    /// <summary>Holds what is written from now on.</summary>
    public void Hold() => _passes = false;

    /// <summary>Lets go of what is held, of which an asynchronous write under way keeps its own part. The stream stays open.</summary>
    public void Release() => _held = new ArrayBufferWriter<byte>();

    /// <summary>Gives the stream what is held through its asynchronous write.</summary>
    public async ValueTask GiveAsync(CancellationToken cancellationToken)
    {
        if (_held.WrittenCount > 0)
        {
            await _output.WriteAsync(_held.WrittenMemory, cancellationToken).ConfigureAwait(false);
            _held.ResetWrittenCount();
        }
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_passes)
        {
            _output.Write(buffer);
        }
        else
        {
            _held.Write(buffer);
        }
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
}
