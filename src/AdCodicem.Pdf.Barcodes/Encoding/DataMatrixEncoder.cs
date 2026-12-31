using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Encodes a content as a Data Matrix (ISO/IEC 16022, ECC 200).</summary>
internal static class DataMatrixEncoder
{
    /// <summary>The codewords that say the ECI of UTF-8, 26: one that announces an ECI, and its number, 1 added.</summary>
    private static ReadOnlySpan<byte> Utf8Designator => [241, 27];

    /// <summary>The one that says that the content is GS1 data, FNC1.</summary>
    private static ReadOnlySpan<byte> Gs1Designator => [DataMatrixEncodation.Function1];

    /// <summary>The codeword after the content, where there is room.</summary>
    private const int Pad = 129;

    /// <summary>The data codewords of the longest block, one of the six of the 120 by 120.</summary>
    private const int LongestBlock = 175;

    /// <summary>Encodes a text.</summary>
    /// <exception cref="ArgumentException">The text is empty, too long, or holds a lone surrogate.</exception>
    public static ModuleMatrix Encode(string text, DataMatrixOptions options)
    {
        // Before a buffer is sized by it. No character of a text is less than a byte.
        CheckLength(text.Length, "characters", options.Shape, nameof(text));
        var buffer = ArrayPool<byte>.Shared.Rent(3 * text.Length);

        try
        {
            if (Utf8.FromUtf16(text, buffer, out var read, out var written, replaceInvalidSequences: false) != OperationStatus.Done)
            {
                throw new ArgumentException(
                    FormattableString.Invariant($"A Data Matrix holds a text in UTF-8, which has no lone surrogate, and the text has U+{(int)text[read]:X4} at {read}."), nameof(text));
            }

            CheckLength(written, "bytes", options.Shape, nameof(text));
            return Encode(buffer.AsSpan(0, written), options.DeclareEncoding && written > text.Length ? Utf8Designator : [], false, options.Shape, nameof(text));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Encodes bytes, whose encoding, if they are a text, is not said.</summary>
    /// <exception cref="ArgumentException">There are none, or too many.</exception>
    public static ModuleMatrix Encode(ReadOnlySpan<byte> content, DataMatrixOptions options)
    {
        CheckLength(content.Length, "bytes", options.Shape, nameof(content));
        return Encode(content, [], false, options.Shape, nameof(content));
    }

    /// <summary>Encodes GS1 data.</summary>
    /// <param name="data">Its element string, in ASCII.</param>
    /// <param name="options">How it is encoded.</param>
    /// <exception cref="ArgumentException">It is too long.</exception>
    public static ModuleMatrix EncodeGs1(string data, DataMatrixOptions options)
    {
        CheckLength(data.Length, "characters", options.Shape, nameof(data));
        return Encode(Encoding.ASCII.GetBytes(data), Gs1Designator, true, options.Shape, nameof(data));
    }

    /// <param name="content">The content.</param>
    /// <param name="designator">What comes before it and says what it is; none where nothing is said.</param>
    /// <param name="gs1">Whether it is GS1 data.</param>
    /// <param name="shape">The shape of the symbol.</param>
    /// <param name="name">The argument to name where it is too long.</param>
    private static ModuleMatrix Encode(ReadOnlySpan<byte> content, ReadOnlySpan<byte> designator, bool gs1, DataMatrixShape shape, string name)
    {
        var plan = ArrayPool<ushort>.Shared.Rent(content.Length);

        try
        {
            var data = designator.Length + DataMatrixEncodation.Plan(content, full: true, plan);

            if (data > DataMatrixSize.Largest(shape).Data)
            {
                var says = designator.IsEmpty ? string.Empty : FormattableString.Invariant($", {designator.Length} of them to say that it is {(gs1 ? "GS1 data" : "in UTF-8")}");
                throw new ArgumentException(
                    FormattableString.Invariant($"{Capacity(shape)}, and this content takes {data} codewords of its {DataMatrixSize.Largest(shape).Data}{says}."), name);
            }

            var size = DataMatrixSize.Holding(data, shape);

            // What only a full symbol saves is one codeword, and there is one at least.
            if (size.Data > data)
            {
                DataMatrixEncodation.Plan(content, full: false, plan);
            }

            return Build(content, designator, gs1, plan, size);
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(plan);
        }
    }

    private static ModuleMatrix Build(ReadOnlySpan<byte> content, ReadOnlySpan<byte> designator, bool gs1, ReadOnlySpan<ushort> plan, DataMatrixSize size)
    {
        var words = ArrayPool<ulong>.Shared.Rent(DataMatrixGrid.Words(size));
        var total = size.Data + (size.Blocks * size.Correction);
        var codewords = ArrayPool<byte>.Shared.Rent(total);

        try
        {
            var data = codewords.AsSpan(0, size.Data);
            designator.CopyTo(data);
            var used = DataMatrixEncodation.Write(content, gs1, plan, data, designator.Length);
            Fill(data, used);
            Correct(codewords.AsSpan(0, total), size);

            var grid = new DataMatrixGrid(size, words);
            grid.Place(codewords.AsSpan(0, total));
            return grid.ToMatrix();
        }
        finally
        {
            ArrayPool<ulong>.Shared.Return(words);
            ArrayPool<byte>.Shared.Return(codewords);
        }
    }

    /// <summary>Fills what is left with pads, to all of which but the first their place, from 1, adds a number that looks random (annex B.1).</summary>
    private static void Fill(Span<byte> data, int used)
    {
        for (var place = used; place < data.Length; place++)
        {
            var pad = place == used ? Pad : Pad + (149 * (place + 1) % 253) + 1;
            data[place] = (byte)(pad > 254 ? pad - 254 : pad);
        }
    }

    /// <summary>Corrects the blocks, whose codewords are dealt in turn, those of correction after those of data.</summary>
    private static void Correct(Span<byte> codewords, DataMatrixSize size)
    {
        var field = GaloisField.DataMatrix;
        Span<byte> generator = stackalloc byte[size.Correction];
        Span<byte> correction = stackalloc byte[size.Correction];
        Span<byte> data = stackalloc byte[LongestBlock];
        ReedSolomon.Generator(field, generator);

        for (var block = 0; block < size.Blocks; block++)
        {
            var length = 0;

            for (var place = block; place < size.Data; place += size.Blocks)
            {
                data[length++] = codewords[place];
            }

            ReedSolomon.Correct(field, generator, data[..length], correction);

            // From the first block again, in the 144 by 144 too, whose last two blocks have a codeword of data less: so has the
            // standard it. BWIPP and Zint go on from the ninth there unless told otherwise, as some scanners read it (github.com/zxing-cpp/zxing-cpp/issues/259).
            for (var place = 0; place < correction.Length; place++)
            {
                codewords[size.Data + block + (place * size.Blocks)] = correction[place];
            }
        }
    }

    /// <summary>Refuses a content no code of a shape holds whatever it is made of, for its length alone: two digits a codeword.</summary>
    private static void CheckLength(int length, string unit, DataMatrixShape shape, string name)
    {
        if (length == 0)
        {
            throw new ArgumentException("A Data Matrix needs a content, and none was given.", name);
        }

        if (length > 2 * DataMatrixSize.Largest(shape).Data)
        {
            throw new ArgumentException(FormattableString.Invariant($"{Capacity(shape)}, and this content has {length} {unit}."), name);
        }
    }

    private static string Capacity(DataMatrixShape shape)
    {
        // Three capitals in two codewords, after the one that leaves ASCII; bytes, after two.
        var data = DataMatrixSize.Largest(shape).Data;
        return FormattableString.Invariant(
            $"A Data Matrix whose shape is {shape} holds at most {2 * data} digits, {((data - 1) / 2 * 3) + ((data - 1) % 2)} capitals and digits, or {data - 2} bytes");
    }
}
