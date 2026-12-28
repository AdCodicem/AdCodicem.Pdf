using System.Buffers.Binary;

namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// Deflate data as at most one <see cref="LineEndingEdit"/> leaves it, read at any bit without being copied: what
/// <see cref="DeflateReader"/> decodes.
/// </summary>
internal readonly ref struct DeflateData
{
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>Where the edit is made; past any data without one.</summary>
    private readonly int _at;

    /// <summary>The byte the edit inserts, or -1.</summary>
    private readonly int _inserted;

    /// <summary>Where, as edited, the bytes after the edit start.</summary>
    private readonly int _resumed;

    /// <summary>Reads <paramref name="data"/> as it is.</summary>
    public DeflateData(ReadOnlySpan<byte> data)
    {
        _data = data;
        _at = int.MaxValue;
        _inserted = -1;
        _resumed = int.MaxValue;
        Length = data.Length;
    }

    /// <summary>Reads <paramref name="data"/> with <paramref name="edit"/> made to the byte at <paramref name="index"/>.</summary>
    public DeflateData(ReadOnlySpan<byte> data, int index, LineEndingEdit edit)
    {
        _data = data;
        (_at, var removed, _inserted) = Describe(index, edit);
        var added = _inserted >= 0 ? 1 : 0;
        Shift = added - removed;
        _resumed = _at + added;
        Length = data.Length + Shift;
    }

    /// <summary>Gets how many bytes the data holds.</summary>
    public int Length { get; }

    /// <summary>Gets how much further the bytes after the edit lie than in the data as the file holds it: -1, 0 or 1.</summary>
    public int Shift { get; }

    /// <summary>Gets where the bytes after the edit start: those from there on are the file's, <see cref="Shift"/> bytes further.</summary>
    public int Resumed => _resumed;

    /// <summary>Gets the byte at <paramref name="index"/>, which lies in the data.</summary>
    public byte this[int index] =>
        index < _at ? _data[index] : index >= _resumed ? _data[index - Shift] : (byte)_inserted;

    /// <summary>Says where <paramref name="edit"/>, named by the byte at <paramref name="index"/>, is made, how many bytes it drops there, and the byte it inserts, or -1.</summary>
    public static (int At, int Removed, int Inserted) Describe(int index, LineEndingEdit edit) => edit switch
    {
        LineEndingEdit.CarriageReturnInserted => (index, 0, '\r'),
        LineEndingEdit.LineFeedReplaced => (index, 1, '\r'),
        LineEndingEdit.CarriageReturnDropped => (index, 1, -1),
        _ => (index + 1, 0, '\n'),
    };

    /// <summary>Gives the bits from <paramref name="bit"/> on, the first in the lowest place: 57 at least, those past the data's end zero.</summary>
    public ulong Bits(long bit)
    {
        var at = (int)(bit >> 3);
        ulong bits;

        // The bytes on one side of the edit are the file's; so are those of data without one.
        var source = at >= _resumed ? at - Shift : at;

        if ((at >= _resumed || at <= _at - sizeof(ulong)) && source <= _data.Length - sizeof(ulong))
        {
            bits = BinaryPrimitives.ReadUInt64LittleEndian(_data[source..]);
        }
        else
        {
            bits = 0;

            for (var i = 0; i < sizeof(ulong) && at + i < Length; i++)
            {
                bits |= (ulong)this[at + i] << (8 * i);
            }
        }

        return bits >> (int)(bit & 7);
    }

    /// <summary>Copies the bytes from <paramref name="start"/> on, which the data holds, into <paramref name="destination"/>.</summary>
    public void CopyTo(int start, Span<byte> destination)
    {
        if (start >= _resumed)
        {
            _data.Slice(start - Shift, destination.Length).CopyTo(destination);
            return;
        }

        if (start <= _at - destination.Length)
        {
            _data.Slice(start, destination.Length).CopyTo(destination);
            return;
        }

        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = this[start + i];
        }
    }
}
