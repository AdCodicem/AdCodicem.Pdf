namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// The output of one decoding filter: it grows as bytes arrive, never past its bound, and says when some did
/// not fit.
/// </summary>
/// <remarks>
/// The framework's growable buffers double their capacity, so near the bound they hold an array up to twice
/// its size, and a write of nothing into a full one still doubles it. This one stops growing at the bound,
/// and hands its array back without a copy when it is exactly full — as it is for every stream that
/// reaches the bound. A size within a quarter of the bound goes straight to the bound, so that a guess
/// or a doubling that lands just short of it is not followed by a second array of nearly the same size.
/// </remarks>
internal sealed class PdfBoundedOutput
{
    private readonly int _maxLength;
    private readonly bool _discard;
    private byte[] _buffer;
    private int _count;

    /// <summary>Starts with room for <paramref name="estimate"/> bytes, or for the bound if that is less.</summary>
    /// <param name="estimate">How many bytes the output is likely to hold.</param>
    /// <param name="maxLength">The most it may hold.</param>
    /// <param name="discard">
    /// Whether the output counts what is written without keeping it, for a decoding whose output nothing reads — the
    /// validator's check of a stream's data, which weighs what it decodes to and what decoding met (ADR 57). It then holds
    /// no array, <see cref="ToArray"/> gives an empty one, and only <see cref="TryWrite"/> is to be called: Flate's output,
    /// the one a check counts, is written so alone.
    /// </param>
    public PdfBoundedOutput(long estimate, int maxLength, bool discard = false)
    {
        _maxLength = Math.Max(maxLength, 0);
        _discard = discard;
        _buffer = discard ? [] : new byte[Size(Math.Max(estimate, 0))];
    }

    /// <summary>Gets the number of bytes written.</summary>
    public int Count => _count;

    /// <summary>Gets the size of the array behind the output, which never exceeds the bound.</summary>
    public int Capacity => _buffer.Length;

    /// <summary>Appends what fits of <paramref name="bytes"/>; false when some of it did not.</summary>
    public bool TryWrite(ReadOnlySpan<byte> bytes)
    {
        var fits = Math.Min(bytes.Length, _maxLength - _count);

        if (fits > 0 && _discard)
        {
            _count += fits;
        }
        else if (fits > 0)
        {
            Reserve(fits);
            bytes[..fits].CopyTo(_buffer.AsSpan(_count));
            _count += fits;
        }

        return fits == bytes.Length;
    }

    /// <summary>Appends what fits of <paramref name="count"/> copies of <paramref name="value"/>; false when some did not.</summary>
    public bool TryFill(byte value, int count)
    {
        var fits = Math.Min(count, _maxLength - _count);

        if (fits > 0)
        {
            Reserve(fits);
            _buffer.AsSpan(_count, fits).Fill(value);
            _count += fits;
        }

        return fits == count;
    }

    /// <summary>
    /// Appends what fits of the <paramref name="length"/> bytes written from <paramref name="start"/>, which the output holds
    /// already; false when some of them did not fit.
    /// </summary>
    public bool TryRepeat(int start, int length)
    {
        var fits = Math.Min(length, _maxLength - _count);

        if (fits > 0)
        {
            Reserve(fits);
            _buffer.AsSpan(start, fits).CopyTo(_buffer.AsSpan(_count));
            _count += fits;
        }

        return fits == length;
    }

    /// <summary>Lets go of what was written, keeping the array behind it, so that the output is written again from its start.</summary>
    public void Clear() => _count = 0;

    /// <summary>Returns what was written: the buffer itself when it is exactly full, a copy otherwise.</summary>
    public byte[] ToArray() => _discard || _count == _buffer.Length ? _buffer : _buffer.AsSpan(0, _count).ToArray();

    private void Reserve(int more)
    {
        var needed = _count + more;

        if (needed > _buffer.Length)
        {
            Array.Resize(ref _buffer, Size(Math.Max((long)_buffer.Length * 2, needed)));
        }
    }

    private int Size(long wanted) => wanted > _maxLength - (_maxLength / 4) ? _maxLength : (int)wanted;
}
