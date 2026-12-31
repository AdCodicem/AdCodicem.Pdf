namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// Reads deflate data (RFC 1951) an element at a time from any <see cref="DeflatePosition"/>, so that decoding can be
/// resumed where the framework's inflater, which gives no access to its state, starts again (#810).
/// </summary>
/// <remarks>
/// <para>
/// It serves <see cref="LineEndingSearch"/>, and <see cref="Content.PdfInlineImageEnd"/>, which needs where the data ends and not what it decodes to: every stream the library reads is decoded by the framework's inflater,
/// which is faster, and which checks what this one says. It takes and refuses the data that one does.
/// </para>
/// <para>
/// It keeps nothing of what the data decodes to, and says of a copy how far back it reads: the caller holds the bytes, and
/// checks the distance against them. Its state is a few numbers and the codes of one block, so it allocates nothing once
/// made. Each element takes a bit of the data at least, so a caller that reads until <see cref="DeflatePosition.Ended"/> or a
/// <see cref="DeflateElement.Fault"/> ends with the data.
/// </para>
/// </remarks>
internal sealed class DeflateReader
{
    /// <summary>The farthest back a copy reads.</summary>
    public const int WindowLength = 32 * 1024;

    /// <summary>The most bytes one element decodes to.</summary>
    public const int MaxElementLength = 258;

    /// <summary>The bits a block of its own codes starts with: its kind, and how many codes it gives.</summary>
    public const int CodeCountBits = 3 + 14;

    private const int LiteralCount = 288;
    private const int DistanceCount = 30;
    private const int EndOfBlock = 256;

    private static readonly HuffmanCode FixedLiterals = MakeFixedLiterals();
    private static readonly HuffmanCode FixedDistances = MakeFixedDistances();

    private readonly HuffmanCode _lengthCode = new(19, 7);
    private readonly HuffmanCode _ownLiterals = new(LiteralCount, 10);
    private readonly HuffmanCode _ownDistances = new(32, 9);
    private readonly byte[] _lengths = new byte[LiteralCount + 32];
    private HuffmanCode _literals = FixedLiterals;
    private HuffmanCode _distances = FixedDistances;

    /// <summary>The order a block gives the lengths of the code of its lengths in.</summary>
    private static ReadOnlySpan<byte> LengthOrder => [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15];

    private static ReadOnlySpan<ushort> LengthBases =>
        [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];

    private static ReadOnlySpan<byte> LengthExtraBits =>
        [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];

    private static ReadOnlySpan<ushort> DistanceBases =>
        [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577];

    /// <summary>Reads the element at <paramref name="position"/>, and moves past it.</summary>
    /// <param name="data">The data.</param>
    /// <param name="position">Where to read, in the block whose codes this reader read last when it is inside one.</param>
    /// <param name="length">How many bytes the element decodes to, <see cref="MaxElementLength"/> at most.</param>
    /// <param name="value">
    /// The byte a <see cref="DeflateElement.Literal"/> gives; how far back a <see cref="DeflateElement.Copy"/> reads, which may
    /// be before the first byte decoded; where in the data the bytes of <see cref="DeflateElement.Stored"/> start.
    /// </param>
    public DeflateElement Read(in DeflateData data, ref DeflatePosition position, out int length, out int value)
    {
        length = 0;
        value = 0;

        var element = !position.InBlock ? ReadBlockStart(data, ref position)
            : position.StoredLeft >= 0 ? ReadStored(ref position, out length, out value)
            : ReadCode(data, ref position, out length, out value);

        // Bits past the end read as zeros: what was read of them was not the data's.
        return position.Bit > 8L * data.Length ? DeflateElement.Fault : element;
    }

    /// <summary>Reads again the codes of the block <paramref name="position"/>, which this reader or another gave for this data, lies in.</summary>
    public void Resume(in DeflateData data, in DeflatePosition position)
    {
        if (position.InBlock)
        {
            var block = new DeflatePosition(position.BlockBit);
            ReadBlockStart(data, ref block);
        }
    }

    private DeflateElement ReadBlockStart(in DeflateData data, ref DeflatePosition position)
    {
        var bits = data.Bits(position.Bit);
        position.BlockBit = position.Bit;
        position.Final = (bits & 1) != 0;
        position.InBlock = true;
        position.StoredLeft = -1;
        position.Bit += 3;

        switch ((bits >> 1) & 3)
        {
            case 0:
                position.Bit = (position.Bit + 7) & ~7L;
                bits = data.Bits(position.Bit);
                position.Bit += 32;
                position.StoredLeft = (int)(bits & 0xFFFF);
                position.InBlock = position.StoredLeft > 0;
                return (int)((bits >> 16) & 0xFFFF) == (position.StoredLeft ^ 0xFFFF) ? DeflateElement.BlockStart : DeflateElement.Fault;

            case 1:
                _literals = FixedLiterals;
                _distances = FixedDistances;
                return DeflateElement.BlockStart;

            case 2:
                return TryReadCodes(data, ref position.Bit) ? DeflateElement.BlockStart : DeflateElement.Fault;

            default:
                return DeflateElement.Fault;
        }
    }

    /// <summary>Reads the codes a block of its own codes starts with (RFC 1951, section 3.2.7).</summary>
    private bool TryReadCodes(in DeflateData data, ref long bit)
    {
        var bits = data.Bits(bit);
        var literals = (int)(bits & 0x1F) + 257;
        var distances = (int)((bits >> 5) & 0x1F) + 1;
        var given = (int)((bits >> 10) & 0xF) + 4;
        bit += 14;

        if (literals > 286 || distances > DistanceCount)
        {
            return false;
        }

        Span<byte> lengths = _lengths;
        lengths[..LengthOrder.Length].Clear();
        bits = data.Bits(bit);

        for (var i = 0; i < given; i++)
        {
            lengths[LengthOrder[i]] = (byte)((bits >> (3 * i)) & 7);
        }

        bit += 3 * given;

        if (!_lengthCode.TryMake(lengths[..LengthOrder.Length], mayBeIncomplete: false))
        {
            return false;
        }

        var count = 0;

        while (count < literals + distances)
        {
            bits = data.Bits(bit);
            var symbol = _lengthCode.Decode(bits, out var used);

            if (symbol < 0)
            {
                return false;
            }

            bits >>= used;

            if (symbol < 16)
            {
                lengths[count++] = (byte)symbol;
                bit += used;
                continue;
            }

            if (symbol == 16 && count == 0)
            {
                return false;
            }

            var (least, extra) = symbol switch
            {
                16 => (3, 2),
                17 => (3, 3),
                _ => (11, 7),
            };
            var repeated = least + (int)(bits & ((1u << extra) - 1));
            bit += used + extra;

            if (repeated > literals + distances - count)
            {
                return false;
            }

            lengths.Slice(count, repeated).Fill(symbol == 16 ? lengths[count - 1] : (byte)0);
            count += repeated;
        }

        _literals = _ownLiterals;
        _distances = _ownDistances;

        // A block without a code for its end could not end.
        return lengths[EndOfBlock] != 0 &&
            _ownLiterals.TryMake(lengths[..literals], mayBeIncomplete: true) &&
            _ownDistances.TryMake(lengths.Slice(literals, distances), mayBeIncomplete: true);
    }

    private static DeflateElement ReadStored(ref DeflatePosition position, out int length, out int value)
    {
        length = Math.Min(position.StoredLeft, MaxElementLength);
        value = (int)(position.Bit >> 3);
        position.StoredLeft -= length;
        position.Bit += 8L * length;
        position.InBlock = position.StoredLeft > 0;
        return DeflateElement.Stored;
    }

    private DeflateElement ReadCode(in DeflateData data, ref DeflatePosition position, out int length, out int value)
    {
        // A length, a distance and their extra bits take 48 bits at most, which one reading of the data gives.
        var bits = data.Bits(position.Bit);
        length = 0;
        value = 0;
        var symbol = _literals.Decode(bits, out var used);

        if (symbol < EndOfBlock)
        {
            if (symbol < 0)
            {
                return DeflateElement.Fault;
            }

            position.Bit += used;
            length = 1;
            value = symbol;
            return DeflateElement.Literal;
        }

        if (symbol == EndOfBlock)
        {
            position.Bit += used;
            position.InBlock = false;
            return DeflateElement.BlockEnd;
        }

        symbol -= EndOfBlock + 1;

        if (symbol >= LengthBases.Length)
        {
            return DeflateElement.Fault;
        }

        int extra = LengthExtraBits[symbol];
        var copied = LengthBases[symbol] + (int)((bits >> used) & ((1u << extra) - 1));
        used += extra;
        symbol = _distances.Decode(bits >> used, out var distanceUsed);

        if (symbol is < 0 or >= DistanceCount)
        {
            return DeflateElement.Fault;
        }

        used += distanceUsed;
        extra = Math.Max(0, (symbol >> 1) - 1);
        value = DistanceBases[symbol] + (int)((bits >> used) & ((1u << extra) - 1));
        length = copied;
        position.Bit += used + extra;
        return DeflateElement.Copy;
    }

    private static HuffmanCode MakeFixedLiterals()
    {
        Span<byte> lengths = stackalloc byte[LiteralCount];
        lengths[..144].Fill(8);
        lengths[144..256].Fill(9);
        lengths[256..280].Fill(7);
        lengths[280..].Fill(8);
        var code = new HuffmanCode(LiteralCount, 9);
        code.TryMake(lengths, mayBeIncomplete: false);
        return code;
    }

    private static HuffmanCode MakeFixedDistances()
    {
        Span<byte> lengths = stackalloc byte[32];
        lengths.Fill(5);
        var code = new HuffmanCode(32, 5);
        code.TryMake(lengths, mayBeIncomplete: false);
        return code;
    }
}
