using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Decodes the LZW of TIFF 6.0 as it is read, whatever its length: <see cref="IO.Filters.LzwFilter"/> gives the whole of a stream
/// at once, and copies its sequences from what it holds of it. Data that uses a code it has not defined ends there.
/// </summary>
/// <param name="data">The encoded data, which this stream closes.</param>
internal sealed class LzwStream(Stream data) : ForwardStream
{
    private const int ClearCode = 256;
    private const int EndOfDataCode = 257;
    private const int FirstFreeCode = 258;

    /// <summary>The size of the code table: codes are at most 12 bits wide.</summary>
    private const int MaxCodes = 4096;

    private readonly byte[] _input = new byte[4096];

    /// <summary>Each code's sequence: that of the code before, and its last byte.</summary>
    private readonly ushort[] _before = new ushort[MaxCodes];
    private readonly byte[] _last = new byte[MaxCodes];

    /// <summary>The sequence of the code last read, put down from its end to its start; no sequence is longer than the table.</summary>
    private readonly byte[] _sequence = new byte[MaxCodes];
    private int _given = MaxCodes;

    private int _read;
    private int _at;
    private int _bits;
    private int _bitCount;
    private int _next = FirstFreeCode;
    private int _codeBits = 9;
    private int _previous = -1;
    private bool _ended;

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var total = 0;

        while (total < buffer.Length)
        {
            if (_given == MaxCodes && !Decode())
            {
                break;
            }

            var part = Math.Min(buffer.Length - total, MaxCodes - _given);
            _sequence.AsSpan(_given, part).CopyTo(buffer[total..]);
            _given += part;
            total += part;
        }

        return total;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            data.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Reads codes up to one that has a sequence, and puts it down; false where the data ends.</summary>
    private bool Decode()
    {
        while (!_ended && TryReadCode(out var code))
        {
            if (code == ClearCode)
            {
                (_next, _codeBits, _previous) = (FirstFreeCode, 9, -1);
                continue;
            }

            // The code being defined is the sequence before and that one's own first byte.
            if (code == EndOfDataCode || code > _next || (code == _next && _previous < 0))
            {
                break;
            }

            _given = MaxCodes;
            var spelled = code;

            if (code == _next)
            {
                _given--;
                spelled = _previous;
            }

            // Each code extends one defined before it, so the walk goes down to a single byte.
            while (spelled >= FirstFreeCode)
            {
                _sequence[--_given] = _last[spelled];
                spelled = _before[spelled];
            }

            _sequence[--_given] = (byte)spelled;

            if (code == _next)
            {
                _sequence[^1] = (byte)spelled;
            }

            if (_previous >= 0 && _next < MaxCodes)
            {
                (_before[_next], _last[_next]) = ((ushort)_previous, (byte)spelled);
                _next++;
            }

            // The width grows one code before it needs to.
            if (_codeBits < 12 && _next + 1 >= 1 << _codeBits)
            {
                _codeBits++;
            }

            _previous = code;
            return true;
        }

        _ended = true;
        return false;
    }

    private bool TryReadCode(out int code)
    {
        while (_bitCount < _codeBits)
        {
            if (_at == _read)
            {
                (_read, _at) = (data.Read(_input), 0);

                if (_read == 0)
                {
                    code = 0;
                    return false;
                }
            }

            _bits = (_bits << 8) | _input[_at++];
            _bitCount += 8;
        }

        _bitCount -= _codeBits;
        code = (_bits >> _bitCount) & ((1 << _codeBits) - 1);
        _bits &= (1 << _bitCount) - 1;
        return true;
    }
}
