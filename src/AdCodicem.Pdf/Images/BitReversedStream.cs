using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>Gives the bytes of a stream with the bits of each in the other order: those of a TIFF file whose <c>FillOrder</c> is 2.</summary>
/// <param name="data">The bytes, which this stream closes.</param>
internal sealed class BitReversedStream(Stream data) : ForwardStream
{
    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var read = data.Read(buffer);
        Reverse(buffer[..read]);
        return read;
    }

    /// <summary>Puts the bits of each byte of <paramref name="bytes"/> in the other order.</summary>
    public static void Reverse(Span<byte> bytes)
    {
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Reversed(bytes[i]);
        }
    }

    /// <summary>Gives <paramref name="value"/> with its bits in the other order: halves swapped, then pairs, then neighbors.</summary>
    public static byte Reversed(int value)
    {
        value = ((value & 0x0F) << 4) | ((value >> 4) & 0x0F);
        value = ((value & 0x33) << 2) | ((value >> 2) & 0x33);
        return (byte)(((value & 0x55) << 1) | ((value >> 1) & 0x55));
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
}
