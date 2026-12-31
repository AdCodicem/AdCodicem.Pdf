using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Encodes a content as the modules of a QR Code, model 2 (ISO/IEC 18004): its segments, its correction, then its place and its mask.</summary>
internal static class QrCodeEncoder
{
    private const int Levels = 4;

    /// <summary>What says that the bytes are in UTF-8: the mode indicator of an ECI, then its number, 26.</summary>
    private const int Utf8Designator = (0b0111 << 8) | 26;
    private const int Utf8DesignatorBits = 12;

    /// <summary>What says that the content is GS1 data: the mode indicator of FNC1 in the first position.</summary>
    private const int Gs1Designator = 0b0101;
    private const int Gs1DesignatorBits = 4;

    /// <summary>How many codewords each version has, data and correction (table 1).</summary>
    private static ReadOnlySpan<ushort> Codewords =>
    [
        26, 44, 70, 100, 134, 172, 196, 242, 292, 346, 404, 466, 532, 581, 655, 733, 815, 901, 991, 1085,
        1156, 1258, 1364, 1474, 1588, 1706, 1828, 1921, 2051, 2185, 2323, 2465, 2611, 2761, 2876, 3034, 3196, 3362, 3532, 3706,
    ];

    /// <summary>How many codewords of correction a block has, by level, then by version (table 9).</summary>
    private static ReadOnlySpan<byte> Corrections =>
    [
        7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28,
        28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30,

        10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26,
        26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28,

        13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30,
        28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30,

        17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28,
        30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30,
    ];

    /// <summary>How many blocks a code is cut into, by level, then by version (table 9).</summary>
    private static ReadOnlySpan<byte> Blocks =>
    [
        1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8,
        8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25,

        1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16,
        17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49,

        1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20,
        23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68,

        1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25,
        25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81,
    ];

    /// <summary>The two bits that say a level, from the lowest (table 12).</summary>
    private static ReadOnlySpan<byte> LevelIndicators => [0b01, 0b00, 0b11, 0b10];

    /// <summary>Gives how many digits a code of a version and of a level holds, the most of any content.</summary>
    public static int DigitCapacity(int version, QrCodeCorrection level)
    {
        // Four bits for the mode, and the length of the segment.
        var bits = (8 * DataCodewords(version, level)) - 4 - (version switch { < 10 => 10, < 27 => 12, _ => 14 });
        return (bits / 10 * 3) + (bits % 10) switch { >= 7 => 2, >= 4 => 1, _ => 0 };
    }

    /// <summary>Encodes a text.</summary>
    /// <exception cref="ArgumentException">The text is empty, too long, or holds a lone surrogate.</exception>
    public static QrCodeSymbol Encode(string text, QrCodeOptions options)
    {
        // Before a buffer is sized by it. No character of a text is less than a byte.
        CheckLength(text.Length, "characters", options.Correction, nameof(text));
        var buffer = ArrayPool<byte>.Shared.Rent(3 * text.Length);

        try
        {
            if (Utf8.FromUtf16(text, buffer, out var read, out var written, replaceInvalidSequences: false) != OperationStatus.Done)
            {
                throw new ArgumentException(
                    FormattableString.Invariant($"A QR Code holds a text in UTF-8, which has no lone surrogate, and the text has U+{(int)text[read]:X4} at {read}."), nameof(text));
            }

            CheckLength(written, "bytes", options.Correction, nameof(text));

            // A text in ASCII has the same bytes in every encoding a reader may guess.
            var (designator, bits) = options.DeclareEncoding && written > text.Length ? (Utf8Designator, Utf8DesignatorBits) : (0, 0);
            return Encode(buffer.AsSpan(0, written), designator, bits, options, nameof(text));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Encodes bytes, whose encoding, if they are a text, is not said.</summary>
    /// <exception cref="ArgumentException">There are none, or too many.</exception>
    public static QrCodeSymbol Encode(ReadOnlySpan<byte> content, QrCodeOptions options)
    {
        CheckLength(content.Length, "bytes", options.Correction, nameof(content));
        return Encode(content, 0, 0, options, nameof(content));
    }

    /// <summary>Encodes GS1 data.</summary>
    /// <param name="data">Its element string, in ASCII.</param>
    /// <param name="options">How it is encoded.</param>
    /// <exception cref="ArgumentException">It is too long.</exception>
    public static QrCodeSymbol EncodeGs1(string data, QrCodeOptions options)
    {
        CheckLength(data.Length, "characters", options.Correction, nameof(data));
        return Encode(Encoding.ASCII.GetBytes(data), Gs1Designator, Gs1DesignatorBits, options, nameof(data));
    }

    /// <param name="content">The content.</param>
    /// <param name="designator">What comes before the first segment and says what the content is.</param>
    /// <param name="designatorBits">How many bits it has; 0 where nothing is said.</param>
    /// <param name="options">How it is encoded.</param>
    /// <param name="name">The argument to name where it is too long.</param>
    private static QrCodeSymbol Encode(ReadOnlySpan<byte> content, int designator, int designatorBits, QrCodeOptions options, string name)
    {
        var plan = ArrayPool<byte>.Shared.Rent(content.Length);

        try
        {
            var version = options.MinimumVersion.Value;
            var bits = 0;

            // The segments change with the range of versions, and a wider range never takes fewer bits: the first version that holds them is the smallest.
            for (var range = Range(version); range < QrCodeSegments.Ranges; range++)
            {
                bits = QrCodeSegments.Plan(content, designator == Gs1Designator, range, options.InBytesAlone, plan) + designatorBits;

                for (; version <= QrCodeVersion.Maximum && Range(version) == range; version++)
                {
                    if (bits <= 8 * DataCodewords(version, options.Correction))
                    {
                        return Build(content, designator, designatorBits, range, plan, version, options.Correction);
                    }
                }
            }

            throw new ArgumentException(
                FormattableString.Invariant($"{Capacity(options.Correction)}, and this content takes {bits} bits of its {8 * DataCodewords(QrCodeVersion.Maximum, options.Correction)}."), name);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(plan);
        }
    }

    private static QrCodeSymbol Build(
        ReadOnlySpan<byte> content, int designator, int designatorBits, int range, ReadOnlySpan<byte> plan, int version, QrCodeCorrection level)
    {
        var data = DataCodewords(version, level);
        var total = Codewords[version - 1];
        var words = ArrayPool<ulong>.Shared.Rent(QrCodeGrid.Words(version));
        var codewords = ArrayPool<byte>.Shared.Rent(data + total);

        try
        {
            var message = codewords.AsSpan(0, data);
            var writer = new BitWriter(message);
            writer.Write(designator, designatorBits);
            QrCodeSegments.Write(content, designator == Gs1Designator, range, plan, ref writer);

            // Four zeros end the segments, or as many as there is room for, and more fill the codeword: the buffer has them. Then 236 and 17 in turn.
            for (var place = (writer.Count + 11) / 8; place < data; place++)
            {
                message[place] = 236;

                if (++place < data)
                {
                    message[place] = 17;
                }
            }

            var symbol = codewords.AsSpan(data, total);
            Interleave(message, symbol, Blocks[Place(version, level)], Corrections[Place(version, level)]);

            var grid = new QrCodeGrid(version, words);
            grid.PlaceData(symbol);
            var mask = grid.Mask(LevelIndicators[(int)level]);
            return new(grid.ToMatrix(), version, mask);
        }
        finally
        {
            ArrayPool<ulong>.Shared.Return(words);
            ArrayPool<byte>.Shared.Return(codewords);
        }
    }

    /// <summary>Cuts the data into blocks, corrects each, and writes the first codeword of each block, then the second, the data before the correction (7.6).</summary>
    private static void Interleave(ReadOnlySpan<byte> data, Span<byte> symbol, int blocks, int corrections)
    {
        var field = GaloisField.QrCode;
        Span<byte> generator = stackalloc byte[corrections];
        Span<byte> correction = stackalloc byte[corrections];
        ReedSolomon.Generator(field, generator);

        // The last blocks have a codeword more, where the data does not divide.
        var length = data.Length / blocks;
        var shorter = blocks - (data.Length % blocks);
        var start = 0;

        for (var block = 0; block < blocks; block++)
        {
            var part = data.Slice(start, block < shorter ? length : length + 1);
            start += part.Length;

            for (var place = 0; place < length; place++)
            {
                symbol[(place * blocks) + block] = part[place];
            }

            if (part.Length > length)
            {
                symbol[(length * blocks) + block - shorter] = part[length];
            }

            ReedSolomon.Correct(field, generator, part, correction);

            for (var place = 0; place < corrections; place++)
            {
                symbol[data.Length + (place * blocks) + block] = correction[place];
            }
        }
    }

    /// <summary>Refuses a content none of the codes of a level holds whatever it is made of, for its length alone.</summary>
    private static void CheckLength(int length, string unit, QrCodeCorrection level, string name)
    {
        if (length == 0)
        {
            throw new ArgumentException("A QR Code needs a content, and none was given.", name);
        }

        if (length > DigitCapacity(QrCodeVersion.Maximum, level))
        {
            throw new ArgumentException(FormattableString.Invariant($"{Capacity(level)}, and this content has {length} {unit}."), name);
        }
    }

    private static string Capacity(QrCodeCorrection level)
    {
        // The largest version has 4 bits for a mode, and 14, 13 and 16 for a length.
        var bits = 8 * DataCodewords(QrCodeVersion.Maximum, level);
        return FormattableString.Invariant(
            $"A QR Code whose level of correction is {level} holds at most {DigitCapacity(QrCodeVersion.Maximum, level)} digits, {(bits - 17) * 2 / 11} capitals and digits, or {(bits - 20) / 8} bytes");
    }

    private static int DataCodewords(int version, QrCodeCorrection level) =>
        Codewords[version - 1] - (Blocks[Place(version, level)] * Corrections[Place(version, level)]);

    private static int Place(int version, QrCodeCorrection level) => ((int)level * (Blocks.Length / Levels)) + version - 1;

    private static int Range(int version) => version switch { < 10 => 0, < 27 => 1, _ => 2 };
}
