using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Gives samples of 16 bits stored least significant byte first as PDF has them, the most significant first, each added to the one
/// before of its color where the rows hold differences: a decoder of PDF would add them byte by byte in the wrong order.
/// </summary>
/// <remarks>Data that ends early, or stops decoding, goes on as zeros: a stream has the length its dictionary gave.</remarks>
/// <param name="samples">The samples, decoded, which this stream closes.</param>
/// <param name="rows">The shape of the rows.</param>
/// <param name="length">How many bytes to give: whole rows.</param>
/// <param name="differenced">Whether each sample but the first of its color in a row is the difference with the one before.</param>
internal sealed class WideSampleStream(Stream samples, SampleRows rows, long length, bool differenced) : ForwardStream
{
    /// <summary>How much is read at once, a whole number of samples.</summary>
    private const int Chunk = 32 * 1024;

    private readonly byte[] _chunk = new byte[(int)Math.Min(Chunk, length)];

    /// <summary>The last sample of each color, up to four of them, and the place in its row of the next one read.</summary>
    private readonly ushort[] _before = new ushort[rows.Colors];
    private long _column;

    private long _left = length;
    private int _held;
    private int _given;

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var total = 0;

        while (total < buffer.Length && (_given < _held || _left > 0))
        {
            if (_given == _held)
            {
                Fill();
            }

            var part = Math.Min(buffer.Length - total, _held - _given);
            _chunk.AsSpan(_given, part).CopyTo(buffer[total..]);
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
            samples.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Fill()
    {
        var chunk = _chunk.AsSpan(0, (int)Math.Min(_chunk.Length, _left));

        // Half a sample is none.
        var read = samples.ReadAtLeast(chunk, chunk.Length, throwOnEndOfStream: false) & ~1;
        chunk[read..].Clear();
        var values = MemoryMarshal.Cast<byte, ushort>(chunk[..read]);

        if (differenced)
        {
            Add(values);
        }
        else
        {
            BinaryPrimitives.ReverseEndianness(values, values);
        }

        (_held, _given) = (chunk.Length, 0);
        _left -= chunk.Length;
    }

    /// <summary>Adds up the differences <paramref name="values"/> are, and puts each in PDF's order of bytes.</summary>
    private void Add(Span<ushort> values)
    {
        var width = rows.Length / sizeof(ushort);

        for (var i = 0; i < values.Length; i++)
        {
            var color = (int)(_column % _before.Length);
            var stored = BitConverter.IsLittleEndian ? values[i] : BinaryPrimitives.ReverseEndianness(values[i]);
            var sample = _column < _before.Length ? stored : (ushort)(_before[color] + stored);
            _before[color] = sample;
            values[i] = BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(sample) : sample;
            _column = _column + 1 == width ? 0 : _column + 1;
        }
    }
}
