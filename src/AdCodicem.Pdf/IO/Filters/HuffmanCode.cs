namespace AdCodicem.Pdf.IO.Filters;

/// <summary>A canonical Huffman code of deflate data (RFC 1951, section 3.2.2), decoded from its lowest bits.</summary>
/// <remarks>
/// A table indexed by the next bits gives the symbols of the short codes; a longer code, which is rare, is found a bit at a
/// time among the codes of each length. Its arrays are made once and filled again for each code: reading a block's
/// codes allocates nothing.
/// </remarks>
/// <param name="symbols">The most symbols the code has.</param>
/// <param name="tableBits">How many bits index the table.</param>
internal sealed class HuffmanCode(int symbols, int tableBits)
{
    /// <summary>The longest code deflate has, in bits.</summary>
    public const int MaxLength = 15;

    /// <summary>For each value of the next bits, a symbol above the four bits of its code's length; 0 for a longer code, or none.</summary>
    private readonly ushort[] _table = new ushort[1 << tableBits];

    /// <summary>How many codes each length has.</summary>
    private readonly ushort[] _counts = new ushort[MaxLength + 1];

    /// <summary>The symbols, in the order of their codes.</summary>
    private readonly ushort[] _symbols = new ushort[symbols];

    /// <summary>Makes the code whose symbols have codes of <paramref name="lengths"/> bits, 0 for a symbol without one.</summary>
    /// <param name="lengths">The lengths, each at most <see cref="MaxLength"/>.</param>
    /// <param name="mayBeIncomplete">
    /// Whether the code may be a lone code of one bit, as zlib allows a code of lengths or of distances to be. A code
    /// without any symbol is always allowed: decoding it faults.
    /// </param>
    /// <returns>Whether the lengths make a code the framework's inflater takes.</returns>
    public bool TryMake(ReadOnlySpan<byte> lengths, bool mayBeIncomplete)
    {
        Array.Clear(_counts);
        Array.Clear(_table);

        foreach (var length in lengths)
        {
            _counts[length]++;
        }

        _counts[0] = 0;
        Span<int> next = stackalloc int[MaxLength + 1];
        Span<int> offsets = stackalloc int[MaxLength + 1];
        var left = 1;
        var code = 0;
        var used = 0;
        var longest = 0;

        for (var length = 1; length <= MaxLength; length++)
        {
            left = (left << 1) - _counts[length];

            if (left < 0)
            {
                return false;
            }

            code = (code + _counts[length - 1]) << 1;
            next[length] = code;
            offsets[length] = used;
            used += _counts[length];
            longest = _counts[length] > 0 ? length : longest;
        }

        if (left > 0 && longest > 0 && !(mayBeIncomplete && longest == 1))
        {
            return false;
        }

        for (var symbol = 0; symbol < lengths.Length; symbol++)
        {
            int length = lengths[symbol];

            if (length == 0)
            {
                continue;
            }

            _symbols[offsets[length]++] = (ushort)symbol;
            var assigned = next[length]++;

            if (length <= tableBits)
            {
                for (var i = Reverse(assigned, length); i < _table.Length; i += 1 << length)
                {
                    _table[i] = (ushort)((symbol << 4) | length);
                }
            }
        }

        return true;
    }

    /// <summary>Decodes the symbol whose code the lowest bits of <paramref name="bits"/> hold.</summary>
    /// <param name="bits">The next bits, <see cref="MaxLength"/> at least.</param>
    /// <param name="length">The length of the symbol's code.</param>
    /// <returns>The symbol, or -1 when the bits start no code.</returns>
    public int Decode(ulong bits, out int length)
    {
        int entry = _table[(int)bits & (_table.Length - 1)];
        length = entry & 0xF;
        return length > 0 ? entry >> 4 : DecodeLong(bits, out length);
    }

    private int DecodeLong(ulong bits, out int length)
    {
        var code = 0;
        var first = 0;
        var index = 0;

        for (length = 1; length <= MaxLength; length++)
        {
            code |= (int)(bits >> (length - 1)) & 1;
            int count = _counts[length];

            if (code - first < count)
            {
                return _symbols[index + code - first];
            }

            index += count;
            first = (first + count) << 1;
            code <<= 1;
        }

        return -1;
    }

    /// <summary>Gives the <paramref name="length"/> bits of <paramref name="code"/> in the order deflate packs them, the first lowest.</summary>
    private static int Reverse(int code, int length)
    {
        var reversed = 0;

        for (var i = 0; i < length; i++)
        {
            reversed = (reversed << 1) | ((code >> i) & 1);
        }

        return reversed;
    }
}
