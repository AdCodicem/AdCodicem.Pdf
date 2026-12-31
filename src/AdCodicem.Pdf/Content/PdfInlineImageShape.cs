using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Content;

/// <summary>What the entries of an inline image say of how long its data is, taken as they are read, without an object made of any.</summary>
internal struct PdfInlineImageShape
{
    private Entry _length;
    private Entry _width;
    private Entry _height;
    private Entry _bits;
    private Entry _space;
    private Entry _mask;
    private Entry _filter;

    private enum Component
    {
        Unknown = -1,
        Missing = 0,
        Gray = 1,
        Rgb = 3,
        Cmyk = 4,
    }

    /// <summary>What a filter writes.</summary>
    internal enum Encoding
    {
        /// <summary>The samples themselves.</summary>
        None = 0,

        /// <summary>Any bytes, of a filter that does not say where they end.</summary>
        Binary = 1,

        /// <summary>Hexadecimal digits, which <c>&gt;</c> ends.</summary>
        Hexadecimal = 2,

        /// <summary>Digits of base 85, which <c>~&gt;</c> ends.</summary>
        Base85 = 3,

        /// <summary>Flate data, whose last block says it is.</summary>
        Flate = 4,

        /// <summary>A JPEG, which a marker ends.</summary>
        Jpeg = 5,

        /// <summary>Run lengths, one of which ends them.</summary>
        RunLength = 6,

        /// <summary>A fax, which codes that end a line, one after the other, may end.</summary>
        Fax = 7,
    }

    /// <summary>Gets what encodes the data as it is written.</summary>
    public readonly Encoding Encoded => (Encoding)_filter.Value;

    /// <summary>Takes an entry, whose value a full name gives over an abbreviated one, and the last over those before.</summary>
    /// <returns>False where the image gave it already, by either name.</returns>
    public bool Take(ReadOnlySpan<byte> key, PdfContentOperand value, ReadOnlySpan<byte> content)
    {
        var number = value.Kind is PdfContentOperandKind.Integer or PdfContentOperandKind.Boolean ? value.Number : -1;

        return key switch
        {
            _ when key.SequenceEqual("L"u8) => _length.Set(number, full: false),
            _ when key.SequenceEqual("Length"u8) => _length.Set(number, full: true),
            _ when key.SequenceEqual("W"u8) => _width.Set(number, full: false),
            _ when key.SequenceEqual("Width"u8) => _width.Set(number, full: true),
            _ when key.SequenceEqual("H"u8) => _height.Set(number, full: false),
            _ when key.SequenceEqual("Height"u8) => _height.Set(number, full: true),
            _ when key.SequenceEqual("BPC"u8) => _bits.Set(number, full: false),
            _ when key.SequenceEqual("BitsPerComponent"u8) => _bits.Set(number, full: true),
            _ when key.SequenceEqual("IM"u8) => _mask.Set(number, full: false),
            _ when key.SequenceEqual("ImageMask"u8) => _mask.Set(number, full: true),
            _ when key.SequenceEqual("CS"u8) => _space.Set((int)Components(value, content), full: false),
            _ when key.SequenceEqual("ColorSpace"u8) => _space.Set((int)Components(value, content), full: true),
            _ when key.SequenceEqual("F"u8) => _filter.Set((int)First(value, content), full: false),
            _ when key.SequenceEqual("Filter"u8) => _filter.Set((int)First(value, content), full: true),
            _ => true,
        };
    }

    /// <summary>
    /// Gives how many bytes of data the image has: what it says, or, where no filter encodes it, what its dimensions take; -1 where
    /// neither tells.
    /// </summary>
    public readonly long Length()
    {
        if (_length.IsGiven && _length.Value is >= 0 and <= int.MaxValue)
        {
            return (long)_length.Value;
        }

        if (_filter.Value != (int)Encoding.None || _width.Value is not (> 0 and <= int.MaxValue) || _height.Value is not (> 0 and <= int.MaxValue))
        {
            return -1;
        }

        // A mask has one bit for each sample, whatever else it says.
        var isMask = _mask.Value == 1;
        var components = isMask ? 1 : _space.Value;
        var bits = isMask ? 1 : _bits.Value;

        if (components <= 0 || bits is not (1 or 2 or 4 or 8 or 16))
        {
            return -1;
        }

        // Below 2^38, times below 2^31: more than any content holds is no length.
        var row = (((long)_width.Value * (long)components * (long)bits) + 7) / 8;
        return row <= int.MaxValue / (long)_height.Value ? row * (long)_height.Value : -1;
    }

    /// <summary>Tells how many components a sample of a color space named in the content has: one of the device's, or indexed.</summary>
    private static Component Components(PdfContentOperand value, ReadOnlySpan<byte> content)
    {
        var text = content[value.Start..value.End];

        if (value.Kind == PdfContentOperandKind.Array)
        {
            var lexer = new PdfLexer(text, 1);
            var family = lexer.Read();
            return family.Kind == PdfTokenKind.Name && (family.Text.SequenceEqual("I"u8) || family.Text.SequenceEqual("Indexed"u8)) ? Component.Gray : Component.Unknown;
        }

        return text switch
        {
            _ when text.SequenceEqual("/G"u8) || text.SequenceEqual("/DeviceGray"u8) => Component.Gray,
            _ when text.SequenceEqual("/RGB"u8) || text.SequenceEqual("/DeviceRGB"u8) => Component.Rgb,
            _ when text.SequenceEqual("/CMYK"u8) || text.SequenceEqual("/DeviceCMYK"u8) => Component.Cmyk,
            _ => Component.Unknown,
        };
    }

    /// <summary>Tells what encodes the data as it is written, the first filter: none where the value is null or an empty array.</summary>
    private static Encoding First(PdfContentOperand value, ReadOnlySpan<byte> content)
    {
        var name = content[value.Start..value.End];

        if (value.Kind == PdfContentOperandKind.Array)
        {
            var lexer = new PdfLexer(content[..value.End], value.Start + 1);
            var first = lexer.Read();

            if (first.Kind == PdfTokenKind.ArrayEnd)
            {
                return Encoding.None;
            }

            name = content[first.Start..first.End];
        }

        return name switch
        {
            _ when value.Kind == PdfContentOperandKind.Null => Encoding.None,
            _ when name.SequenceEqual("/AHx"u8) || name.SequenceEqual("/ASCIIHexDecode"u8) => Encoding.Hexadecimal,
            _ when name.SequenceEqual("/A85"u8) || name.SequenceEqual("/ASCII85Decode"u8) => Encoding.Base85,
            _ when name.SequenceEqual("/Fl"u8) || name.SequenceEqual("/FlateDecode"u8) => Encoding.Flate,
            _ when name.SequenceEqual("/DCT"u8) || name.SequenceEqual("/DCTDecode"u8) => Encoding.Jpeg,
            _ when name.SequenceEqual("/RL"u8) || name.SequenceEqual("/RunLengthDecode"u8) => Encoding.RunLength,
            _ when name.SequenceEqual("/CCF"u8) || name.SequenceEqual("/CCITTFaxDecode"u8) => Encoding.Fax,
            _ => Encoding.Binary,
        };
    }

    private struct Entry
    {
        private bool _isFull;

        public bool IsGiven { get; private set; }

        public double Value { get; private set; }

        public bool Set(double value, bool full)
        {
            var first = !IsGiven;

            if (full || !_isFull)
            {
                Value = value;
                _isFull = full;
                IsGiven = true;
            }

            return first;
        }
    }
}
