namespace AdCodicem.Pdf.Barcodes;

/// <summary>Writes numbers as bits, the highest first, into codewords of eight.</summary>
internal ref struct BitWriter
{
    private readonly Span<byte> _codewords;

    /// <summary>Initializes a writer.</summary>
    /// <param name="codewords">Where the bits go: as many as they need, which its caller has checked.</param>
    public BitWriter(Span<byte> codewords)
    {
        _codewords = codewords;
        codewords.Clear();
    }

    /// <summary>Gets how many bits are written.</summary>
    public int Count { get; private set; }

    /// <summary>Writes the lowest bits of a number.</summary>
    public void Write(int value, int bits)
    {
        while (bits > 0)
        {
            var room = 8 - (Count % 8);
            var taken = int.Min(room, bits);
            bits -= taken;
            _codewords[Count / 8] |= (byte)(((value >> bits) & ((1 << taken) - 1)) << (room - taken));
            Count += taken;
        }
    }
}
