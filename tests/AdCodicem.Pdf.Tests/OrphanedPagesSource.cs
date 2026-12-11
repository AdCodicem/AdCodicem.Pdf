using System.Globalization;
using System.Text;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A file of any number of orphaned pages, made as it is read rather than held: a catalog, a root whose <c>/Count</c> lies
/// over its one page, an empty node, then <c>count</c> pages under that node, which no tree reaches, each written in the
/// same number of bytes so that its offset is a product, and a classic table that lists them all (M05, #823).
/// </summary>
/// <remarks>
/// A million pages make a file of some 117 MB, which this source serves a record at a time: the test holds none of it.
/// </remarks>
internal sealed class OrphanedPagesSource : PdfFileSource
{
    /// <summary>The object number of the first orphan.</summary>
    private const int First = 10;

    /// <summary>The bytes each orphan's object takes, its padding included.</summary>
    private const int RecordLength = 96;

    /// <summary>The bytes of one row of a classic cross-reference table.</summary>
    private const int RowLength = 20;

    private static ReadOnlySpan<byte> EndObject => "\nendobj\n"u8;

    private static ReadOnlySpan<byte> Page => " 0 obj\n<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>"u8;

    private static readonly string[] Fixed =
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 7 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>",
        "<< /Type /Pages /Kids [] /Count 0 >>",
    ];

    private readonly int _count;
    private readonly byte[] _head;
    private readonly long[] _fixedOffsets = new long[Fixed.Length];
    private readonly long _recordsEnd;
    private readonly byte[] _tableHead;
    private readonly long _rowsStart;
    private readonly long _rowsEnd;
    private readonly byte[] _tail;
    private readonly byte[] _scratch = new byte[RecordLength];

    /// <summary>Initializes a file of <paramref name="count"/> orphaned pages.</summary>
    public OrphanedPagesSource(int count)
    {
        _count = count;
        var head = new StringBuilder("%PDF-1.7\n");

        for (var index = 0; index < Fixed.Length; index++)
        {
            _fixedOffsets[index] = head.Length;
            _ = head.Append(CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{Fixed[index]}\nendobj\n");
        }

        _head = Encoding.ASCII.GetBytes(head.ToString());
        _recordsEnd = _head.Length + ((long)count * RecordLength);
        _tableHead = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"xref\n0 {Size}\n"));
        _rowsStart = _recordsEnd + _tableHead.Length;
        _rowsEnd = _rowsStart + ((long)Size * RowLength);
        _tail = Encoding.ASCII.GetBytes(string.Create(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {Size} /Root 1 0 R /ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>] >>\nstartxref\n{_recordsEnd}\n%%EOF\n"));
        Length = _rowsEnd + _tail.Length;
    }

    /// <inheritdoc/>
    public override long Length { get; }

    /// <summary>Gets the table's <c>/Size</c>: one past the last orphan's number.</summary>
    private int Size => First + _count;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        var read = 0;

        while (read < buffer.Length && offset < Length)
        {
            var piece = Piece(offset, out var within);
            var length = Math.Min(piece.Length - within, buffer.Length - read);
            piece.Slice(within, length).CopyTo(buffer[read..]);
            read += length;
            offset += length;
        }

        return read;
    }

    /// <summary>The piece of the file <paramref name="offset"/> falls in, and where in it.</summary>
    private ReadOnlySpan<byte> Piece(long offset, out int within)
    {
        if (offset < _head.Length)
        {
            within = (int)offset;
            return _head;
        }

        if (offset < _recordsEnd)
        {
            var record = (offset - _head.Length) / RecordLength;
            within = (int)(offset - _head.Length - (record * RecordLength));
            return Record(First + (int)record);
        }

        if (offset < _rowsStart)
        {
            within = (int)(offset - _recordsEnd);
            return _tableHead;
        }

        if (offset < _rowsEnd)
        {
            var row = (offset - _rowsStart) / RowLength;
            within = (int)(offset - _rowsStart - (row * RowLength));
            return Row((int)row);
        }

        within = (int)(offset - _rowsEnd);
        return _tail;
    }

    /// <summary>The object of orphan <paramref name="number"/>, padded with blanks inside its dictionary to its record's length.</summary>
    /// <remarks>Made without allocating, so that what a test measures of the reader's allocations is the reader's alone.</remarks>
    private Span<byte> Record(int number)
    {
        var span = _scratch.AsSpan();
        span.Fill((byte)' ');
        _ = number.TryFormat(span, out var digits, provider: CultureInfo.InvariantCulture);
        Page.CopyTo(span[digits..]);
        EndObject.CopyTo(span[(RecordLength - EndObject.Length)..]);
        return span;
    }

    /// <summary>The table's row for object <paramref name="number"/>: the head's objects and the orphans in use, the rest free.</summary>
    private Span<byte> Row(int number)
    {
        var span = _scratch.AsSpan(0, RowLength);
        long offset = number switch
        {
            >= 1 and <= 4 => _fixedOffsets[number - 1],
            >= First => _head.Length + ((long)(number - First) * RecordLength),
            _ => -1,
        };

        if (offset < 0)
        {
            (number == 0 ? "0000000000 65535 f\r\n"u8 : "0000000000 00000 f\r\n"u8).CopyTo(span);
        }
        else
        {
            _ = offset.TryFormat(span, out _, "D10", CultureInfo.InvariantCulture);
            " 00000 n\r\n"u8.CopyTo(span[10..]);
        }

        return span;
    }
}
