using System.Buffers;
using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Makes the <c>glyf</c> and <c>loca</c> tables of a WOFF 2.0 font from their transform (section 5.1), seven streams and two bitmaps.</summary>
/// <remarks>
/// A glyph's flags are packed as Google's decoder packs them, a run of equal ones counted: the format leaves that choice to the
/// decoder. Each point takes a byte of the flags and one of the triplets at least, each contour one of the counts, and each
/// glyph two of its own: the work follows the data, and what it writes is some six times it at most.
/// </remarks>
internal sealed class Woff2GlyphDecoder : IDisposable
{
    private const int GlyphHeaderLength = 10;

    /// <summary>The most points a glyph has. No guard (ADR 34): <c>maxp</c> states the most of any glyph on 16 bits, so no valid font has more.</summary>
    private const int MaxPoints = 65535;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly SfntBuilder _font;
    private readonly int _glyphs;
    private readonly bool _longLocations;

    /// <summary>Where each glyph starts in the table, and where the last ends.</summary>
    private readonly int[] _locations;

    /// <summary>The distances of the points of a glyph from the one before, x and y in turn.</summary>
    private int[] _deltas = [];

    /// <summary>The flags of a glyph as the font packs them.</summary>
    private byte[] _flags = [];

    /// <summary>Prepares the decoding of <paramref name="data"/> into <paramref name="font"/>.</summary>
    public Woff2GlyphDecoder(ReadOnlyMemory<byte> data, SfntBuilder font)
    {
        _data = data;
        _font = font;
        var header = new FontDataReader(data.Span);
        header.Read(2 * sizeof(ushort));
        _glyphs = header.ReadUInt16();
        _longLocations = header.ReadUInt16() != 0;

        // Before the array of the locations: each glyph has two bytes of the first stream.
        if (_glyphs * sizeof(ushort) > data.Length)
        {
            throw WebFontException.Malformed("has a transformed glyf table shorter than its glyphs ask for");
        }

        _locations = ArrayPool<int>.Shared.Rent(_glyphs + 1);
    }

    /// <summary>Writes the <c>glyf</c> table.</summary>
    public void WriteGlyphs()
    {
        var reader = new FontDataReader(_data.Span);
        reader.ReadUInt16();
        var withOverlaps = (reader.ReadUInt16() & 1) != 0;
        reader.Read(2 * sizeof(ushort));
        Span<uint> lengths = stackalloc uint[7];

        foreach (ref var length in lengths)
        {
            length = reader.ReadUInt32();
        }

        var streams = new Streams
        {
            Contours = new FontDataReader(reader.Read(lengths[0])),
            Points = new FontDataReader(reader.Read(lengths[1])),
            Flags = new FontDataReader(reader.Read(lengths[2])),
            Triplets = new FontDataReader(reader.Read(lengths[3])),
            Composites = new FontDataReader(reader.Read(lengths[4])),
            Boxes = new FontDataReader(reader.Read(lengths[5])),
            Instructions = new FontDataReader(reader.Read(lengths[6])),
        };
        var boxed = streams.Boxes.Read(sizeof(uint) * (((long)_glyphs + 31) >> 5));
        var overlaps = withOverlaps ? reader.Read(((long)_glyphs + 7) >> 3) : default;
        var start = _font.Length;

        for (var glyph = 0; glyph < _glyphs; glyph++)
        {
            _locations[glyph] = _font.Length - start;
            var contours = streams.Contours.ReadUInt16();
            var isBoxed = IsSet(boxed, glyph);

            switch (contours)
            {
                case 0:
                    if (isBoxed)
                    {
                        throw WebFontException.Malformed("has a box for an empty glyph");
                    }

                    break;

                case ushort.MaxValue:
                    if (!isBoxed)
                    {
                        throw WebFontException.Malformed("has a composite glyph without a box");
                    }

                    WriteComposite(ref streams);
                    break;

                default:
                    WriteSimple(ref streams, contours, isBoxed, withOverlaps && IsSet(overlaps, glyph));
                    break;
            }

            _font.Pad(start);
        }

        _locations[_glyphs] = _font.Length - start;
    }

    /// <summary>Writes the <c>loca</c> table of what <see cref="WriteGlyphs"/> wrote.</summary>
    public void WriteLocations()
    {
        // In halves, on 16 bits: a glyph is a whole number of words long.
        if (!_longLocations && _locations[_glyphs] / 2 > ushort.MaxValue)
        {
            throw WebFontException.Malformed("has more glyph data than its loca table can locate");
        }

        for (var i = 0; i <= _glyphs; i++)
        {
            if (_longLocations)
            {
                _font.AppendUInt32((uint)_locations[i]);
            }
            else
            {
                _font.AppendUInt16(_locations[i] / 2);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        ArrayPool<int>.Shared.Return(_locations);
        ArrayPool<int>.Shared.Return(_deltas);
        ArrayPool<byte>.Shared.Return(_flags);
        _deltas = [];
        _flags = [];
    }

    private static bool IsSet(ReadOnlySpan<byte> bitmap, int glyph) => (bitmap[glyph >> 3] & (0x80 >> (glyph & 7))) != 0;

    private void WriteComposite(ref Streams streams)
    {
        const int WordArguments = 0x0001;
        const int Scaled = 0x0008;
        const int MoreComponents = 0x0020;
        const int ScaledTwice = 0x0040;
        const int Transformed = 0x0080;
        const int Instructed = 0x0100;

        _font.AppendUInt16(-1);
        streams.Boxes.Read(4 * sizeof(ushort)).CopyTo(_font.Append(4 * sizeof(ushort)));
        var instructed = false;
        int flags;

        do
        {
            flags = streams.Composites.ReadUInt16();
            instructed |= (flags & Instructed) != 0;

            // The component's glyph, its place, and its scale: one number, two, or a matrix of four.
            var length = sizeof(ushort) + ((flags & WordArguments) != 0 ? 4 : 2) +
                ((flags & Scaled) != 0 ? 2 : (flags & ScaledTwice) != 0 ? 4 : (flags & Transformed) != 0 ? 8 : 0);
            _font.AppendUInt16(flags);
            streams.Composites.Read(length).CopyTo(_font.Append(length));
        }
        while ((flags & MoreComponents) != 0);

        if (instructed)
        {
            WriteInstructions(ref streams);
        }
    }

    private void WriteInstructions(ref Streams streams)
    {
        var length = streams.Triplets.ReadPacked();
        _font.AppendUInt16(length);
        streams.Instructions.Read(length).CopyTo(_font.Append(length));
    }

    private void WriteSimple(ref Streams streams, int contours, bool isBoxed, bool overlaps)
    {
        var header = _font.Length;
        _font.AppendUInt16(contours);
        _font.Append(GlyphHeaderLength - sizeof(ushort));
        var points = 0;

        for (var i = 0; i < contours; i++)
        {
            points += streams.Points.ReadPacked();

            if (points > MaxPoints)
            {
                throw WebFontException.Malformed("has a glyph of more points than a font can have");
            }

            _font.AppendUInt16(points - 1);
        }

        var box = DecodePoints(streams.Flags.Read(points), ref streams.Triplets, overlaps, out var flags, out var horizontal, out var vertical);
        var written = _font.Written(header + sizeof(ushort), GlyphHeaderLength - sizeof(ushort));

        if (isBoxed)
        {
            streams.Boxes.Read(written.Length).CopyTo(written);
        }
        else
        {
            BinaryPrimitives.WriteInt16BigEndian(written, unchecked((short)box.Left));
            BinaryPrimitives.WriteInt16BigEndian(written[2..], unchecked((short)box.Bottom));
            BinaryPrimitives.WriteInt16BigEndian(written[4..], unchecked((short)box.Right));
            BinaryPrimitives.WriteInt16BigEndian(written[6..], unchecked((short)box.Top));
        }

        WriteInstructions(ref streams);
        _flags.AsSpan(0, flags).CopyTo(_font.Append(flags));
        WriteDeltas(_font.Append(horizontal), 0, points);
        WriteDeltas(_font.Append(vertical), 1, points);
    }

    /// <summary>Decodes the points of a glyph into <see cref="_deltas"/> and <see cref="_flags"/>, and gives the box of them all.</summary>
    private Box DecodePoints(
        ReadOnlySpan<byte> coded, ref FontDataReader triplets, bool overlaps, out int flagsLength, out int horizontal, out int vertical)
    {
        const int OnCurve = 0x01;
        const int Repeated = 0x08;
        const int Overlapping = 0x40;
        const int NotOnCurveCode = 0x80;
        const int MostRepeats = 255;

        Grow(ref _deltas, 2 * coded.Length);
        Grow(ref _flags, 2 * coded.Length);
        flagsLength = 0;
        horizontal = 0;
        vertical = 0;
        var last = -1;
        var repeats = 0;
        var x = 0;
        var y = 0;
        var box = default(Box);

        for (var i = 0; i < coded.Length; i++)
        {
            var (dx, dy) = ReadTriplet(coded[i] & (NotOnCurveCode - 1), ref triplets);
            _deltas[2 * i] = dx;
            _deltas[(2 * i) + 1] = dy;
            var flag = ((coded[i] & NotOnCurveCode) == 0 ? OnCurve : 0) | (overlaps && i == 0 ? Overlapping : 0) |
                FlagOf(dx, 0x02, 0x10, ref horizontal) | FlagOf(dy, 0x04, 0x20, ref vertical);

            if (flag == last && repeats < MostRepeats)
            {
                if (repeats == 0)
                {
                    _flags[flagsLength - 1] |= Repeated;
                    flagsLength++;
                }

                _flags[flagsLength - 1] = (byte)++repeats;
            }
            else
            {
                _flags[flagsLength++] = (byte)flag;
                repeats = 0;
            }

            last = flag;

            // At most 65,535 points of 65,535 each: the sums wrap for data that no font has, whose box is as wrong.
            x = unchecked(x + dx);
            y = unchecked(y + dy);
            box = i == 0 ? new Box(x, y, x, y) : new Box(Math.Min(box.Left, x), Math.Min(box.Bottom, y), Math.Max(box.Right, x), Math.Max(box.Top, y));
        }

        return box;
    }

    /// <summary>Gives the bits a flag has for a distance: on a byte, whose sign the second bit is; none, which it says; or on two bytes.</summary>
    private static int FlagOf(int delta, int isByte, int sameOrPositive, ref int length)
    {
        if (delta == 0)
        {
            return sameOrPositive;
        }

        if (delta is > -256 and < 256)
        {
            length++;
            return isByte | (delta > 0 ? sameOrPositive : 0);
        }

        length += sizeof(short);
        return 0;
    }

    /// <summary>Writes the distances of <paramref name="points"/> points along an axis, 0 for x and 1 for y.</summary>
    private void WriteDeltas(Span<byte> destination, int axis, int points)
    {
        var at = 0;

        for (var i = 0; i < points; i++)
        {
            var delta = _deltas[(2 * i) + axis];

            if (delta is > -256 and < 256)
            {
                if (delta != 0)
                {
                    destination[at++] = (byte)Math.Abs(delta);
                }
            }
            else
            {
                BinaryPrimitives.WriteInt16BigEndian(destination[at..], unchecked((short)delta));
                at += sizeof(short);
            }
        }
    }

    /// <summary>Reads the distances of a point from the one before, on one to four bytes as <paramref name="code"/>, of 0 to 127, says (WOFF 2.0, section 5.2).</summary>
    private static (int X, int Y) ReadTriplet(int code, ref FontDataReader triplets)
    {
        var bytes = triplets.Read(code < 84 ? 1 : code < 120 ? 2 : code < 124 ? 3 : 4);
        int x;
        int y;

        switch (code)
        {
            case < 10:
                return (0, Signed(code, ((code & 14) << 7) + bytes[0]));

            case < 20:
                return (Signed(code, (((code - 10) & 14) << 7) + bytes[0]), 0);

            case < 84:
                x = 1 + ((code - 20) & 0x30) + (bytes[0] >> 4);
                y = 1 + (((code - 20) & 0x0C) << 2) + (bytes[0] & 0x0F);
                break;

            case < 120:
                x = 1 + (((code - 84) / 12) << 8) + bytes[0];
                y = 1 + ((((code - 84) % 12) >> 2) << 8) + bytes[1];
                break;

            case < 124:
                x = (bytes[0] << 4) + (bytes[1] >> 4);
                y = ((bytes[1] & 0x0F) << 8) + bytes[2];
                break;

            default:
                x = (bytes[0] << 8) + bytes[1];
                y = (bytes[2] << 8) + bytes[3];
                break;
        }

        return (Signed(code, x), Signed(code >> 1, y));
    }

    private static int Signed(int code, int value) => (code & 1) != 0 ? value : -value;

    private static void Grow<T>(ref T[] array, int length)
    {
        if (array.Length < length)
        {
            ArrayPool<T>.Shared.Return(array);
            array = ArrayPool<T>.Shared.Rent(length);
        }
    }

    /// <summary>The box of a glyph's points.</summary>
    private readonly record struct Box(int Left, int Bottom, int Right, int Top);

    /// <summary>The streams of the transform, each read in the order of the glyphs.</summary>
    private ref struct Streams
    {
        public FontDataReader Contours;
        public FontDataReader Points;
        public FontDataReader Flags;
        public FontDataReader Triplets;
        public FontDataReader Composites;
        public FontDataReader Boxes;
        public FontDataReader Instructions;
    }
}
