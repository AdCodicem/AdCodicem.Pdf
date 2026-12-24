using System.Buffers.Binary;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Reads the boxes of a JPEG 2000 file (ISO/IEC 15444-1, annex I) and the main header of its codestream (annex A), or that of a
/// raw codestream: its size, its resolution, its transparency and what its colors are. The coded data is not read, but for the
/// headers of its tile-parts where the metadata is stripped, which lead to its end.
/// </summary>
/// <remarks>
/// Each box moves the walk forward by its length, eight bytes at least, as does each tile-part, twelve at least, and boxes are
/// entered two deep, by name: the walk ends by the file's length, and holds nothing of a box but its fields.
/// </remarks>
internal sealed class Jpeg2000Container
{
    private const uint SignatureBox = 0x6A502020; // jP and two spaces
    private const uint FileType = 0x66747970; // ftyp
    private const uint Header = 0x6A703268; // jp2h
    private const uint Codestream = 0x6A703263; // jp2c
    private const uint ColorSpecification = 0x636F6C72; // colr
    private const uint ChannelDefinition = 0x63646566; // cdef
    private const uint Resolution = 0x72657320; // res and a space
    private const uint CaptureResolution = 0x72657363; // resc
    private const uint DisplayResolution = 0x72657364; // resd
    private const uint ReaderRequirements = 0x72726571; // rreq
    private const uint CodestreamHeader = 0x6A706368; // jpch
    private const uint LayerHeader = 0x6A706C68; // jplh
    private const uint Composition = 0x636F6D70; // comp
    private const uint FragmentTable = 0x6674626C; // ftbl
    private const uint BaselineBrand = 0x6A703220; // jp2 and a space

    private const int StartOfTile = 0xFF90;
    private const int EndOfCodestream = 0xFFD9;

    /// <summary>How long the segment that starts a tile-part is, its marker included.</summary>
    private const int TileHeaderLength = 12;

    private const int Comment = 0xFF64;

    private readonly ImageCursor _cursor;
    private readonly bool _strip;
    private readonly ImagePieceBudget _budget;
    private readonly ImagePieces _data;
    private readonly List<ImageFinding> _findings;

    private long _width;
    private long _height;
    private int _components;
    private bool _codestream;
    private bool _color;
    private bool _specified;
    private string? _extension;

    /// <summary>Whether the file can say its colors where a baseline reader does not look: null for them says no more than it does.</summary>
    private bool _composed;
    private int _alpha;
    private bool _truncated;
    private ImageResolution? _capture;
    private ImageResolution? _display;

    private Jpeg2000Container(ImageCursor cursor, ImagePieceBudget budget, bool strip, List<ImageFinding> findings)
    {
        _cursor = cursor;
        _strip = strip;
        _budget = budget;
        _data = new ImagePieces(budget);
        _findings = findings;
    }

    /// <summary>Tells a JP2 file by its signature box, and a raw codestream by its first two markers.</summary>
    public static bool Matches(ReadOnlySpan<byte> start) => IsFile(start) || IsCodestream(start);

    /// <summary>Reads the file <paramref name="cursor"/> walks.</summary>
    /// <param name="cursor">The file.</param>
    /// <param name="budget">What its pieces are counted against.</param>
    /// <param name="strip">Whether its metadata is left out of the image's data.</param>
    /// <param name="findings">Where what the page takes otherwise than the file says goes.</param>
    /// <returns>The file's one frame.</returns>
    /// <exception cref="PdfImageException">The headers are damaged, or say something a page cannot take.</exception>
    public static ImageFrame Read(ImageCursor cursor, ImagePieceBudget budget, bool strip, List<ImageFinding> findings)
    {
        var container = new Jpeg2000Container(cursor, budget, strip, findings);
        Span<byte> start = stackalloc byte[12];
        cursor.Position = 0;

        if (cursor.TryRead(start) && IsFile(start))
        {
            container.WalkFile();
        }
        else
        {
            container.ReadCodestream(0, cursor.Length, header: null);
        }

        return container.Frame();
    }

    private static bool IsFile(ReadOnlySpan<byte> start) => start.StartsWith("\0\0\0\u000CjP  \r\n"u8) && start.Length >= 12 && start[10] == 0x87 && start[11] == 0x0A;

    private static bool IsCodestream(ReadOnlySpan<byte> start) => start is [0xFF, 0x4F, 0xFF, 0x51, ..];

    /// <summary>A box: its type, where its content starts and where it ends, and whether the file goes on that far.</summary>
    private readonly record struct Box(uint Type, long Start, long Content, long End, bool Cut);

    /// <summary>
    /// Reads the header of the box at <paramref name="at"/>, within a container that ends at <paramref name="limit"/>: null
    /// where there is none, or one whose length no box has.
    /// </summary>
    private Box? ReadBox(long at, long limit)
    {
        _cursor.Position = at;

        if (limit - at < 8 || !_cursor.TryReadUInt32(out var length) || !_cursor.TryReadUInt32(out var type))
        {
            return null;
        }

        var content = at + 8;

        switch (length)
        {
            case 0:
                return new Box(type, at, content, limit, false);
            case 1:
                if (limit - at < 16 || !_cursor.TryReadUInt32(out var high) || !_cursor.TryReadUInt32(out var low))
                {
                    return null;
                }

                var extended = ((ulong)high << 32) | low;

                if (extended < 16)
                {
                    return null;
                }

                content = at + 16;
                return extended > (ulong)(limit - at) ? new Box(type, at, content, limit, true) : new Box(type, at, content, at + (long)extended, false);
            case < 8:
                return null;
            default:
                return length > limit - at ? new Box(type, at, content, limit, true) : new Box(type, at, content, at + length, false);
        }
    }

    private void WalkFile()
    {
        var at = 0L;
        var kept = 0L;

        while (ReadBox(at, _cursor.Length) is { } box)
        {
            at = box.End;

            switch (box.Type)
            {
                case SignatureBox or ReaderRequirements:
                    break;
                case FileType:
                    ReadFileType(box);
                    break;
                case Header:
                    ReadHeader(box);
                    break;
                case Codestream when !_codestream:
                    _truncated = box.Cut;

                    // Stripped, the codestream adds its own bytes, the header of its box before them.
                    if (_strip)
                    {
                        _data.Add(kept, box.Start - kept);
                        kept = box.End;
                    }

                    ReadCodestream(box.Content, box.End, box);
                    break;
                case Codestream or CodestreamHeader or LayerHeader or Composition:
                    _composed = true;
                    Extends("it holds several codestreams, or composes them");
                    break;
                case FragmentTable:
                    Extends("its codestream is in fragments");

                    if (_strip)
                    {
                        // The table gives offsets in the file, which leaving a box out would shift.
                        throw new PdfImageException(
                            PdfImageFault.Unsupported,
                            "The JPEG 2000 file holds its codestream in fragments, placed by offsets its metadata cannot be left out without breaking: keep its metadata (PdfImagePageOptions.Metadata).");
                    }

                    break;
                default:
                    // Metadata: XML, UUID, labels, associations, intellectual property, and what no reader of images reads.
                    if (_strip)
                    {
                        _data.Add(kept, box.Start - kept);
                        kept = box.End;
                    }

                    break;
            }
        }

        if (!_codestream)
        {
            throw Damaged("it holds no codestream");
        }

        // Bytes after the last box that are no box are carried with the rest, or left out with the metadata.
        _data.Add(kept, (_strip ? at : _cursor.Length) - kept);
    }

    /// <summary>Reads the brand and the brands the file is compatible with: one that names no baseline reader needs another.</summary>
    private void ReadFileType(Box box)
    {
        _cursor.Position = box.Content;

        if (!_cursor.TryReadUInt32(out var brand) || brand == BaselineBrand)
        {
            return;
        }

        _cursor.Position = box.Content + 8;

        while (box.End - _cursor.Position >= 4 && _cursor.TryReadUInt32(out var compatible))
        {
            if (compatible == BaselineBrand)
            {
                return;
            }
        }

        _composed = true;
        Extends("its brand names no baseline reader");
    }

    private void ReadHeader(Box header)
    {
        var at = header.Content;

        while (ReadBox(at, header.End) is { } box)
        {
            at = box.End;
            _cursor.Position = box.Content;

            switch (box.Type)
            {
                case ColorSpecification:
                    // One method read by a baseline reader is enough: an enumerated color space, or a restricted profile.
                    _specified = true;
                    _color |= _cursor.ReadByte() is 1 or 2;
                    break;
                case ChannelDefinition:
                    ReadChannels(box);
                    break;
                case Resolution:
                    ReadResolutions(box);
                    break;
            }
        }
    }

    /// <summary>Looks for a channel that gives the whole image's opacity, plain or multiplied into the colors.</summary>
    private void ReadChannels(Box box)
    {
        if (!_cursor.TryReadUInt16(out var count))
        {
            return;
        }

        Span<byte> entry = stackalloc byte[6];

        for (var i = 0; i < count && box.End - _cursor.Position >= entry.Length && _cursor.TryRead(entry); i++)
        {
            var (type, association) = (BinaryPrimitives.ReadUInt16BigEndian(entry[2..]), BinaryPrimitives.ReadUInt16BigEndian(entry[4..]));

            if (type is 1 or 2 && association == 0)
            {
                _alpha = type;
                return;
            }
        }
    }

    private void ReadResolutions(Box resolutions)
    {
        var at = resolutions.Content;
        Span<byte> fields = stackalloc byte[10];

        while (ReadBox(at, resolutions.End) is { } box)
        {
            at = box.End;

            if (box.Type is not (CaptureResolution or DisplayResolution) || box.End - box.Content < fields.Length)
            {
                continue;
            }

            _cursor.Position = box.Content;

            if (!_cursor.TryRead(fields))
            {
                return;
            }

            // The rows' resolution, then the columns', each a quotient and a power of ten, in points a meter.
            var y = Scaled(fields, 0, (sbyte)fields[8]);
            var x = Scaled(fields, 4, (sbyte)fields[9]);
            var resolution = ImageResolution.PerMeter(x, y);

            if (box.Type == CaptureResolution)
            {
                _capture ??= resolution;
            }
            else
            {
                _display ??= resolution;
            }
        }
    }

    /// <summary>Gives a quotient and its power of ten; 0, no resolution, for one over zero.</summary>
    private static double Scaled(ReadOnlySpan<byte> fields, int at, int exponent)
    {
        double divisor = BinaryPrimitives.ReadUInt16BigEndian(fields[(at + 2)..]);
        return divisor == 0 ? 0 : BinaryPrimitives.ReadUInt16BigEndian(fields[at..]) / divisor * Math.Pow(10, exponent);
    }

    /// <summary>
    /// Reads the main header of the codestream from <paramref name="start"/> to <paramref name="end"/>, and adds its bytes to
    /// the data where its metadata is stripped or it is the whole file: the box that holds it, <paramref name="header"/>, with it.
    /// </summary>
    private void ReadCodestream(long start, long end, Box? header)
    {
        Span<byte> size = stackalloc byte[42];
        _cursor.Position = start;

        // SOC, then SIZ: its marker, its length, its capabilities, the grid, the image's place on it, the tiles, the components.
        if (end - start < size.Length || !_cursor.TryRead(size) || !IsCodestream(size))
        {
            throw Damaged("its codestream has no size marker");
        }

        var capabilities = BinaryPrimitives.ReadUInt16BigEndian(size[6..]);
        _width = (long)BinaryPrimitives.ReadUInt32BigEndian(size[8..]) - BinaryPrimitives.ReadUInt32BigEndian(size[16..]);
        _height = (long)BinaryPrimitives.ReadUInt32BigEndian(size[12..]) - BinaryPrimitives.ReadUInt32BigEndian(size[20..]);
        _components = BinaryPrimitives.ReadUInt16BigEndian(size[40..]);
        _codestream = true;

        if (_width is <= 0 or > int.MaxValue || _height is <= 0 or > int.MaxValue || _components == 0)
        {
            throw Damaged("its size marker gives no size an image has");
        }

        if ((capabilities & 0x8000) != 0)
        {
            Extends("its codestream uses extensions of part 2");
        }
        else if ((capabilities & 0x4000) != 0)
        {
            Extends("its codestream uses high-throughput coding");
        }

        if (!_strip)
        {
            if (header is null)
            {
                _data.Add(start, end - start);
            }

            return;
        }

        var body = new ImagePieces(_budget);
        var kept = start;
        var at = start + 2;

        // The markers of the main header, up to the first tile's: each segment moves the walk by its length, two bytes at least.
        while (end - at >= 2)
        {
            _cursor.Position = at;

            if (!_cursor.TryReadUInt16(out var marker) || marker is StartOfTile or EndOfCodestream or < 0xFF00)
            {
                break;
            }

            // A marker without a segment, which a decoder passes over (ISO/IEC 15444-1, A.1.1).
            if (marker is >= 0xFF30 and <= 0xFF3F)
            {
                at += 2;
                continue;
            }

            // A segment that goes past the end is taken for one cut there: a length that is damaged cannot be told from it.
            if (end - at < 4 || !_cursor.TryReadUInt16(out var length) || length + 2 > end - at)
            {
                _truncated = true;
                break;
            }

            if (length < 2)
            {
                break;
            }

            // A comment, the one marker that decodes nothing.
            if (marker == Comment)
            {
                body.Add(kept, at - kept);
                kept = at + length + 2;
            }

            at += length + 2;
        }

        body.Add(kept, EndOfImage(at, end) - kept);

        if (header is { } box)
        {
            if (body.Length == end - start)
            {
                _data.Add(box.Start, start - box.Start);
            }
            else
            {
                _data.Write(BoxHeader(box.Type, body.Length));
            }
        }

        for (var i = 0; i < body.Count; i++)
        {
            _data.Add(body[i].Offset, body[i].Length);
        }
    }

    /// <summary>
    /// Gives where the codestream whose first tile-part is at <paramref name="at"/> ends, at most <paramref name="end"/>: past
    /// its last marker. Tile-parts that do not follow one another are damaged, and the last one can leave its length out: what
    /// comes after them stays, since the code of the last marker can stand within a tile-part too.
    /// </summary>
    private long EndOfImage(long at, long end)
    {
        // Each tile-part gives its length, its header's at least.
        while (end - at >= TileHeaderLength)
        {
            _cursor.Position = at;

            if (!_cursor.TryReadUInt16(out var marker) || marker != StartOfTile)
            {
                break;
            }

            _cursor.Position = at + 6;

            // No length, 0, is that of a last tile-part that goes to the end of the codestream.
            if (!_cursor.TryReadUInt32(out var length) || length < TileHeaderLength)
            {
                return end;
            }

            if (length > end - at)
            {
                _truncated = true;
                return end;
            }

            at += length;
        }

        _cursor.Position = at;

        if (end - at < 2)
        {
            _truncated = true;
            return end;
        }

        var read = _cursor.TryReadUInt16(out var last);

        // A tile-part cut in its header.
        _truncated |= last == StartOfTile;
        return read && last == EndOfCodestream ? at + 2 : end;
    }

    /// <summary>Gives the header of a box of <paramref name="type"/> whose content is <paramref name="length"/> bytes long.</summary>
    private static byte[] BoxHeader(uint type, long length)
    {
        // The length counts the header: 8 bytes, a length past four bytes taking 8 more.
        var extended = length + 8 > uint.MaxValue;
        var header = new byte[extended ? 16 : 8];
        BinaryPrimitives.WriteUInt32BigEndian(header, extended ? 1 : (uint)(length + 8));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), type);

        if (extended)
        {
            BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(8), length + 16);
        }

        return header;
    }

    private ImageFrame Frame()
    {
        if (_specified && !_color)
        {
            Extends("its colors are given by a method of part 2");
        }

        if (_truncated)
        {
            _findings.Add(new ImageFinding(
                0,
                PdfOperationCode.ImageDataTruncated,
                "The JPEG 2000 file ends before its codestream does: what it holds of it was carried."));
        }

        if (_extension is not null)
        {
            _findings.Add(new ImageFinding(
                0,
                PdfOperationCode.ImageExtensionsCarried,
                $"The JPEG 2000 file goes past the baseline PDF asks its readers to decode: {_extension}. It was carried unchanged, and a reader may not show it."));
        }

        return new ImageFrame
        {
            Width = (int)_width,
            Height = (int)_height,
            Tiles = ImageTile.Whole((int)_width, (int)_height, _data),
            Filter = "JPXDecode",
            ColorSpace = _specified || _composed ? null : AssumedColors(),
            SoftMaskInData = _alpha,
            Resolution = _capture is { IsPlausible: true } ? _capture : _display ?? _capture,
            Version = 15,
        };
    }

    /// <summary>Gives the device color space of as many components as the image has, its opacity aside: the file names none.</summary>
    private string AssumedColors()
    {
        var colors = _components - (_alpha == 0 ? 0 : 1);
        var space = colors switch
        {
            1 => "DeviceGray",
            3 => "DeviceRGB",
            4 => "DeviceCMYK",
            _ => throw new PdfImageException(
                PdfImageFault.Unsupported,
                string.Create(CultureInfo.InvariantCulture, $"The JPEG 2000 file does not say what its {_components} components are: a page takes 1, 3 or 4 without it, as gray, RGB or CMYK.")),
        };

        _findings.Add(new ImageFinding(
            0,
            PdfOperationCode.ImageColorAssumed,
            string.Create(CultureInfo.InvariantCulture, $"The JPEG 2000 file does not say what its colors are: its {colors} component{(colors == 1 ? " was" : "s were")} read as {space}.")));
        return space;
    }

    private void Extends(string what) => _extension ??= what;

    private static PdfImageException Damaged(string what) => new(PdfImageFault.Damaged, $"The JPEG 2000 file is damaged: {what}.");
}
