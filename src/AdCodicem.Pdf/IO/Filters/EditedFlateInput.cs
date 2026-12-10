namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// The encoded bytes of a Flate stream as one <see cref="LineEndingEdit"/> leaves them, handed to a decoder without being
/// copied: the bytes before the edit, the byte it inserts, if any, then the bytes after the one it drops or replaces, if
/// any. Like <see cref="FlateInput"/>, it notices when the decoder asks for bytes past their end.
/// </summary>
internal sealed class EditedFlateInput : Stream
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _at;
    private readonly int _removed;
    private readonly int _inserted;
    private readonly int _length;
    private int _position;

    /// <summary>Hands over <paramref name="data"/> with <paramref name="edit"/> made to the byte at <paramref name="index"/>.</summary>
    /// <param name="data">The encoded bytes, as the file holds them.</param>
    /// <param name="index">The byte the edit names: the line feed or carriage return it is made at.</param>
    /// <param name="edit">The edit, other than <see cref="LineEndingEdit.None"/>.</param>
    public EditedFlateInput(ReadOnlyMemory<byte> data, int index, LineEndingEdit edit)
    {
        _data = data;
        (_at, _removed, _inserted) = edit switch
        {
            LineEndingEdit.CarriageReturnInserted => (index, 0, (int)'\r'),
            LineEndingEdit.LineFeedReplaced => (index, 1, '\r'),
            LineEndingEdit.CarriageReturnDropped => (index, 1, -1),
            _ => (index + 1, 0, '\n'),
        };
        _length = data.Length - _removed + (_inserted >= 0 ? 1 : 0);
    }

    /// <summary>Gets a value indicating whether the reader asked for bytes when none were left.</summary>
    public bool ReadPastEnd { get; private set; }

    /// <summary>Gets how many bytes the reader was handed.</summary>
    public int BytesRead => _position;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        if (_position == _length)
        {
            ReadPastEnd = true;
            return 0;
        }

        var wanted = Math.Min(buffer.Length, FlateInput.ChunkLength);
        int count;

        if (_position < _at)
        {
            // The bytes before the edit, as the file holds them.
            count = Math.Min(wanted, _at - _position);
            _data.Span.Slice(_position, count).CopyTo(buffer);
        }
        else if (_position == _at && _inserted >= 0)
        {
            count = 1;
            buffer[0] = (byte)_inserted;
        }
        else
        {
            // The bytes after the edit, shifted by what it inserted and dropped.
            var source = _position - (_inserted >= 0 ? 1 : 0) + _removed;
            count = Math.Min(wanted, _data.Length - source);
            _data.Span.Slice(source, count).CopyTo(buffer);
        }

        _position += count;
        return count;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
