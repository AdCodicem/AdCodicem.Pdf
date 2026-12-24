using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Reads the chunks of a PNG file (ISO/IEC 15948): its size, its colors, its transparency, its resolution and its orientation.
/// Its compressed data is a stream of a PDF document as it is, unless the image is interlaced or holds an opacity for each pixel:
/// its samples are then made as they are read (<see cref="PngSamples"/>).
/// </summary>
/// <remarks>
/// Each chunk moves the walk past itself, twelve bytes at least: the walk ends by the file's length. A palette is held, 768 bytes
/// at most, and the start of an EXIF chunk; anything else is a place in the file. The checksum of a chunk is compared for the two the
/// rest is read by, the header and the palette of an indexed image: a decoder of the data sees none of the others.
/// </remarks>
internal sealed class PngContainer
{
    private const uint Header = 0x49484452; // IHDR
    private const uint Palette = 0x504C5445; // PLTE
    private const uint Data = 0x49444154; // IDAT
    private const uint End = 0x49454E44; // IEND
    private const uint Transparency = 0x74524E53; // tRNS
    private const uint PhysicalSize = 0x70485973; // pHYs
    private const uint Profile = 0x69434350; // iCCP
    private const uint StandardRgb = 0x73524742; // sRGB
    private const uint Gamma = 0x67414D41; // gAMA
    private const uint Chromaticities = 0x6348524D; // cHRM
    private const uint CodingPoints = 0x63494350; // cICP
    private const uint AnimationControl = 0x6163544C; // acTL
    private const uint Exif = 0x65584966; // eXIf
    private const uint Text = 0x74455874; // tEXt
    private const uint CompressedText = 0x7A545874; // zTXt
    private const uint InternationalText = 0x69545874; // iTXt
    private const uint Time = 0x74494D45; // tIME
    private const uint Provenance = 0x63614258; // caBX, of C2PA

    /// <summary>The bit that tells a chunk a decoder may ignore from one it must understand: that of its first letter's case.</summary>
    private const uint Ancillary = 0x20000000;

    private const int Indexed = 3;

    /// <summary>What a chunk takes past its content: its length, its type and its checksum.</summary>
    private const int Around = 12;

    /// <summary>How much of an EXIF chunk is read: as much as a JPEG file's segment holds, whose first directory comes first.</summary>
    private const int ExifLength = 64 * 1024;

    /// <summary>
    /// The most bytes a byte of Flate data decodes to: a block of matches of 258 bytes, two bits each. A header that asks for more
    /// than the data gives at that rate, and than is always made, lies, or the data was cut near its start: refused, so that the
    /// blank rows made do not follow a number the file states.
    /// </summary>
    private const int GreatestRatio = 1032;

    /// <summary>
    /// What samples may take whatever the data's length: a scan at 300 dots per inch takes 35 MB, and one of a white page, cut, is
    /// still a page.
    /// </summary>
    private const int AlwaysMade = 64 * 1024 * 1024;

    /// <summary>
    /// How many rows are held at once at most while samples are made and written: two a pass of an interlaced image, the row put
    /// together and its samples, for the colors and for the opacity, and three to predict them.
    /// </summary>
    private const int RowsHeld = 20;

    /// <summary>What the rows held may take under any guard: a caller who bounds what a stream decodes to closely does not bound these.</summary>
    private const int RowsAlwaysHeld = 1024 * 1024;

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly PdfFileSource _file;
    private readonly ImageCursor _cursor;
    private readonly ImagePieceBudget _budget;
    private readonly List<ImageFinding> _findings;
    private readonly ImagePieces _data;
    private readonly ImageCost _cost;

    private int _width;
    private int _height;
    private int _bits;
    private int _type;
    private bool _interlaced;
    private byte[] _palette = [];
    private byte[] _transparency = [];
    private bool _transparent;
    private (long Offset, long Length)? _profile;
    private long _profileLength;
    private ImageResolution? _resolution;
    private double _aspect = 1;
    private ExifData? _exif;
    private bool _standard;
    private bool _calibrated;
    private bool _coded;
    private bool _animated;
    private bool _truncated;
    private long _metadata;

    private PngContainer(PdfFileSource file, ImageCursor cursor, ImagePieceBudget budget, List<ImageFinding> findings, ImageCost cost)
    {
        _file = file;
        _cursor = cursor;
        _budget = budget;
        _findings = findings;
        _cost = cost;
        _data = new ImagePieces(budget);
    }

    /// <summary>Tells a PNG file by its first eight bytes, which a transfer that changed its line ends would have changed.</summary>
    public static bool Matches(ReadOnlySpan<byte> start) => start.StartsWith(Signature);

    /// <summary>Reads the file <paramref name="cursor"/> walks.</summary>
    /// <param name="file">The file, whose data is inflated from where it lies.</param>
    /// <param name="cursor">The walk over it.</param>
    /// <param name="budget">What it may cost, and the guards it is read under.</param>
    /// <param name="rewrites">Whether samples may be encoded otherwise than the file encodes them.</param>
    /// <param name="check">Whether data whose samples are made is read to its end first, to tell what it lacks.</param>
    /// <param name="findings">Where what the page takes otherwise than the file says goes.</param>
    /// <param name="cost">Takes how many bytes were decoded, a file refused included.</param>
    /// <param name="cancellationToken">Cancels the check of the data.</param>
    /// <returns>The file's one frame.</returns>
    /// <exception cref="PdfImageException">The headers are damaged, or the image is one that must be encoded otherwise, against <paramref name="rewrites"/>.</exception>
    /// <exception cref="PdfLimitExceededException">The image's samples pass <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>.</exception>
    public static ImageFrame Read(PdfFileSource file, ImageCursor cursor, ImagePieceBudget budget, bool rewrites, bool check, List<ImageFinding> findings, ImageCost cost, CancellationToken cancellationToken)
    {
        var container = new PngContainer(file, cursor, budget, findings, cost);
        container.Walk();
        return container.Frame(rewrites, check, cancellationToken);
    }

    private void Walk()
    {
        ReadHeader();
        var at = 8L + Around + 13;

        while (true)
        {
            _cursor.Position = at;

            if (!_cursor.TryReadUInt32(out var length) || !_cursor.TryReadUInt32(out var type))
            {
                Cut("before its last chunk");
                return;
            }

            var content = at + 8;

            // A chunk that runs past the file's end is the last there is: of the image's data, what the file holds of it.
            if (length > Math.Max(0, _cursor.Length - content - 4))
            {
                if (type == Data)
                {
                    _data.Add(content, Math.Min(length, _cursor.Length - content));
                }

                Cut(string.Create(CultureInfo.InvariantCulture, $"within the chunk at offset {at}"));
                return;
            }

            if (type == End)
            {
                _metadata += _cursor.Length - content - length - 4;
                return;
            }

            ReadChunk(type, content, length);
            at = content + length + 4;
        }
    }

    /// <summary>Ends the walk of a file that ends <paramref name="where"/>: refused where it held none of the image's data yet.</summary>
    private void Cut(string where)
    {
        if (_data.Length == 0)
        {
            throw Damaged($"it ends {where}, and holds no data");
        }

        _truncated = true;
    }

    private void ReadHeader()
    {
        _cursor.Position = 8;
        Span<byte> chunk = stackalloc byte[4 + 4 + 13 + 4];

        if (!_cursor.TryRead(chunk) || BinaryPrimitives.ReadUInt32BigEndian(chunk) != 13 || BinaryPrimitives.ReadUInt32BigEndian(chunk[4..]) != Header)
        {
            throw Damaged("it does not start with its header");
        }

        if (Checksum(chunk[4..21]) != BinaryPrimitives.ReadUInt32BigEndian(chunk[21..]))
        {
            throw Damaged("its header's checksum disagrees with it");
        }

        var header = chunk[8..21];
        var (width, height) = (BinaryPrimitives.ReadUInt32BigEndian(header), BinaryPrimitives.ReadUInt32BigEndian(header[4..]));
        (_bits, _type) = (header[8], header[9]);

        if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
        {
            throw Damaged(string.Create(CultureInfo.InvariantCulture, $"its header gives {width} by {height} pixels"));
        }

        var known = _type switch
        {
            0 => _bits is 1 or 2 or 4 or 8 or 16,
            Indexed => _bits is 1 or 2 or 4 or 8,
            2 or 4 or 6 => _bits is 8 or 16,
            _ => false,
        };

        if (!known)
        {
            throw Damaged(string.Create(CultureInfo.InvariantCulture, $"its header gives color type {_type} with {_bits} bits a sample, which PNG does not define"));
        }

        if (header[10] != 0 || header[11] != 0 || header[12] > 1)
        {
            throw Unsupported("is compressed, filtered or interlaced by a method PNG does not define");
        }

        (_width, _height, _interlaced) = ((int)width, (int)height, header[12] == 1);
    }

    private void ReadChunk(uint type, long content, uint length)
    {
        var before = _data.Length == 0;

        switch (type)
        {
            case Data:
                _data.Add(content, length);
                break;
            case Palette when before && _type == Indexed && _palette.Length == 0:
                ReadPalette(length);
                break;
            case Transparency when before && !_transparent:
                ReadTransparency(length);
                break;
            case PhysicalSize when length == 9:
                ReadPhysicalSize();
                break;
            case Profile when _profile is null:
                _profile = (content, length);
                break;
            case StandardRgb:
                _standard = true;
                break;
            case Gamma or Chromaticities:
                _calibrated = true;
                break;
            case CodingPoints:
                _coded = true;
                break;
            case AnimationControl:
                _animated = true;
                break;
            case Exif:
                _metadata += length + Around;
                ReadExif(length);
                break;
            case Text or CompressedText or InternationalText or Time or Provenance:
                _metadata += length + Around;
                break;
            case Palette or Header:
                break;
            default:
                if ((type & Ancillary) == 0)
                {
                    throw Unsupported(string.Create(CultureInfo.InvariantCulture, $"holds a chunk that says how its data is read and that PNG does not define, 0x{type:X8}"));
                }

                break;
        }
    }

    private void ReadPalette(uint length)
    {
        // The type and the content, then the checksum.
        Span<byte> chunk = stackalloc byte[4 + 768 + 4];

        if (length is 0 or > 768 || length % 3 != 0)
        {
            throw Damaged(string.Create(CultureInfo.InvariantCulture, $"its palette is {length} bytes long"));
        }

        chunk = chunk[..(int)(length + 8)];
        _cursor.Position -= 4;

        if (!_cursor.TryRead(chunk) || Checksum(chunk[..^4]) != BinaryPrimitives.ReadUInt32BigEndian(chunk[^4..]))
        {
            throw Damaged("its palette's checksum disagrees with it");
        }

        // Colors past those the samples can name are none's.
        _palette = chunk[4..^4][..Math.Min((int)length, 3 << _bits)].ToArray();
    }

    private void ReadTransparency(uint length)
    {
        var most = _type switch { 0 => 2, 2 => 6, Indexed => _palette.Length / 3, _ => 0 };

        // A color is given whole; a palette's opacities may stop before its colors, and mean nothing past them.
        if (most == 0 || (_type != Indexed && length != most))
        {
            return;
        }

        var values = new byte[Math.Min(length, most)];

        if (_cursor.TryRead(values))
        {
            _transparency = values;
            _transparent = values.Length > 0;
        }
    }

    private void ReadPhysicalSize()
    {
        Span<byte> size = stackalloc byte[9];

        if (!_cursor.TryRead(size))
        {
            return;
        }

        double x = BinaryPrimitives.ReadUInt32BigEndian(size);
        double y = BinaryPrimitives.ReadUInt32BigEndian(size[4..]);

        if (size[8] == 1)
        {
            _resolution = ImageResolution.PerMeter(x, y);
        }
        else if (x > 0 && y > 0)
        {
            // The pixels' shape alone: as many columns as rows a unit for a square.
            _aspect = x / y;
        }
    }

    private void ReadExif(uint length)
    {
        if (_exif is not null)
        {
            return;
        }

        var count = (int)Math.Min(length, ExifLength);
        var segment = ArrayPool<byte>.Shared.Rent(count);

        try
        {
            if (_cursor.TryRead(segment.AsSpan(0, count)))
            {
                // The data alone, which PNG asks for, or after what a JPEG file puts before it.
                var data = segment.AsSpan(0, count);
                _exif = ExifData.Read(data.StartsWith("Exif\0\0"u8) ? data[6..] : data);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(segment);
        }
    }

    private ImageFrame Frame(bool rewrites, bool check, CancellationToken cancellationToken)
    {
        if (_data.Length == 0)
        {
            throw Damaged("it holds no data");
        }

        if (_type == Indexed && _palette.Length == 0)
        {
            throw Damaged("its palette is missing");
        }

        var channels = _type switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        var alpha = _type is 4 or 6;
        var image = new PngImage(_width, _height, _bits, channels, _interlaced, _data);
        var opacities = _type == Indexed && _transparent ? _transparency : [];
        var key = ColorKey(opacities);
        var partial = opacities.Length > 0 && key is null && opacities.AsSpan().ContainsAnyExcept((byte)255);
        var made = _interlaced || alpha || partial;

        if (made)
        {
            var why = _interlaced ? "is interlaced" : alpha ? "holds an opacity for each pixel beside its colors" : "has a palette whose colors are partly transparent";

            if (!rewrites)
            {
                throw new PdfImageException(
                    PdfImageFault.RewriteRefused,
                    $"The PNG file {why}, which no stream of a PDF document holds: it must be encoded otherwise, without loss, and {nameof(PdfImagePageOptions)}.{nameof(PdfImagePageOptions.AllowLosslessRewrites)} is false.");
            }

            CheckLength(image, partial);
            Report(PdfOperationCode.ImageRewritten, _interlaced || alpha
                ? $"The PNG file {why}: its samples were encoded otherwise, without loss."
                : $"The PNG file {why}: its data was kept, and the opacity of its pixels written beside it.");
        }

        _cost.Read += made && check ? image.DecodedLength : 0;

        if (made ? check && !PngRows.AreWhole(_file, image, cancellationToken) : _truncated)
        {
            Report(PdfOperationCode.ImageDataTruncated, made
                ? "The PNG file ends before its image does, or its data is damaged: what it holds of it was carried, and the samples it lacks are zero."
                : "The PNG file ends before its last chunk: what it holds of its image was carried.");
        }

        ReportLeftOut();
        var colors = _type is 0 or 4 ? 1 : 3;

        return new ImageFrame
        {
            Width = _width,
            Height = _height,
            Tiles = _interlaced || alpha
                ? ImageTile.Whole(_width, _height, PngSamples.Colors(image, alpha, _type == Indexed))
                : ImageTile.Whole(_width, _height, _data, string.Create(CultureInfo.InvariantCulture, $"<</Predictor 15/Colors {channels}/BitsPerComponent {_bits}/Columns {_width}>>")),
            Filter = _interlaced || alpha ? null : "FlateDecode",
            BitsPerComponent = _bits,
            ColorSpace = colors == 1 ? "DeviceGray" : "DeviceRGB",
            Profile = _profile is { } profile ? ReadProfile(profile.Offset, profile.Length, colors, cancellationToken) : null,
            ProfileLength = _profileLength,
            Palette = _type == Indexed ? _palette : null,
            ColorKey = key,
            SoftMask = alpha ? new ImageSoftMask(PngSamples.Opacity(image), _bits) : partial ? new ImageSoftMask(PngSamples.Opacity(image, opacities), 8) : null,
            Orientation = _exif?.Orientation ?? 1,
            Resolution = _resolution is { IsPlausible: true } ? _resolution : _exif?.Resolution ?? _resolution,
            PixelAspect = _aspect,
            Version = _bits == 16 ? 15 : 14,
        };
    }

    /// <summary>Holds what the samples take, and the rows held of them, to the guard on what a stream decodes to, and the samples to what the data can decode to.</summary>
    /// <exception cref="PdfImageException">The data cannot decode to the samples the header says.</exception>
    /// <exception cref="PdfLimitExceededException">The samples pass the guard, or the rows held of them.</exception>
    private void CheckLength(PngImage image, bool partial)
    {
        var most = Math.Max(image.DecodedLength, partial ? (long)_width * _height : 0);
        var bound = _budget.Guard.Bound(PdfLimit.DecodedStream);

        if (most > bound)
        {
            throw _budget.Guard.Refusal(PdfLimit.DecodedStream, $"The samples of a PNG image that must be encoded otherwise take {CountText.Bytes(most)}, past {CountText.Bytes(bound)}.");
        }

        if (image.DecodedLength > Math.Max(AlwaysMade, _data.Length * GreatestRatio))
        {
            throw Damaged(string.Create(CultureInfo.InvariantCulture, $"its data is too short for {_width} by {_height} pixels"));
        }

        var held = Math.Max(image.Row, partial ? _width : 0) * RowsHeld;

        if (held > Math.Max(bound, RowsAlwaysHeld))
        {
            throw _budget.Guard.Refusal(PdfLimit.DecodedStream, $"The rows held of a PNG image that must be encoded otherwise take {CountText.Bytes(held)}, past {CountText.Bytes(bound)}.");
        }
    }

    /// <summary>
    /// Gives the range of samples drawn transparent, where the file says it as PDF does: one gray or one color, or colors of
    /// the palette that follow one another, all of them transparent and the others opaque; null for none, and for others.
    /// </summary>
    private string? ColorKey(ReadOnlySpan<byte> opacities)
    {
        if (!_transparent)
        {
            return null;
        }

        if (_type == Indexed)
        {
            var first = opacities.IndexOf((byte)0);

            if (first < 0)
            {
                return null;
            }

            var last = opacities.LastIndexOf((byte)0);
            return opacities[first..(last + 1)].ContainsAnyExcept((byte)0) || opacities[..first].ContainsAnyExcept((byte)255) || opacities[(last + 1)..].ContainsAnyExcept((byte)255)
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"[{first} {last}]");
        }

        var key = new System.Text.StringBuilder("[");

        for (var i = 0; i < _transparency.Length; i += 2)
        {
            // Two bytes whatever the samples take, of which the low bits alone are theirs.
            var value = BinaryPrimitives.ReadUInt16BigEndian(_transparency.AsSpan(i)) & ((1 << _bits) - 1);
            _ = key.Append(CultureInfo.InvariantCulture, $"{(i == 0 ? string.Empty : " ")}{value} {value}");
        }

        return key.Append(']').ToString();
    }

    private void ReportLeftOut()
    {
        if (_coded || (_calibrated && !_standard && _profile is null))
        {
            Report(PdfOperationCode.ImageCalibrationIgnored, "The PNG file says what its colors are by a gamma, chromaticities or code points: they were not carried, and its samples have the color space of its profile, or else the device color space of their components.");
        }

        if (_animated)
        {
            Report(PdfOperationCode.ImageFramesSkipped, "The PNG file is animated: the page shows its default image alone.");
        }

        if (_metadata > 0)
        {
            Report(PdfOperationCode.ImageMetadataStripped, $"{CountText.Bytes(_metadata)} of the PNG file's metadata, or past its image, were left out: a stream of a PDF document holds the samples of a PNG image alone.");
        }
    }

    /// <summary>
    /// Reads the profile of an <c>iCCP</c> chunk, whose compressed bytes a stream holds as they are; null, and reported, for one
    /// that cannot be used.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The profile passes the guard on what a stream decodes to.</exception>
    private IccProfile? ReadProfile(long offset, long length, int components, CancellationToken cancellationToken)
    {
        // The name, 79 bytes at most, a zero, and the compression method.
        Span<byte> start = stackalloc byte[81];
        start = start[..(int)Math.Min(start.Length, length)];
        _cursor.Position = offset;
        var named = _cursor.TryRead(start) ? start.IndexOf((byte)0) : -1;
        var why = "it is damaged";
        IccProfile? profile = null;

        if (named >= 0 && named + 1 < start.Length && start[named + 1] == 0)
        {
            var data = new ImagePieces(_budget);
            data.Add(offset + named + 2, length - named - 2);
            Span<byte> header = stackalloc byte[IccProfile.HeaderLength];
            var (read, whole) = Inflate(data, header, cancellationToken);
            _profileLength = whole;
            profile = IccProfile.Read(header[..read], data, whole, components, out why) is { } found ? found with { Filter = "FlateDecode" } : null;
        }

        if (profile is null)
        {
            Report(PdfOperationCode.ImageColorProfileIgnored, $"The image's ICC profile was not used: {why}. The image was given the device color space of its components.");
        }

        return profile;
    }

    /// <summary>Reads the start of a profile into <paramref name="header"/>, and counts the profile's bytes up to the length it states.</summary>
    /// <returns>How many bytes of the header were read, and how many bytes the profile has.</returns>
    private (int Header, long Length) Inflate(ImagePieces data, Span<byte> header, CancellationToken cancellationToken)
    {
        // How long the profile is, its own header says.
        using var inflater = InflatedStream.Over(_file, data, long.MaxValue);
        var read = 0;

        while (read < header.Length && inflater.Read(header[read..]) is > 0 and var count)
        {
            read += count;
        }

        long total = read;
        var stated = BinaryPrimitives.ReadUInt32BigEndian(header);
        var bound = _budget.Guard.Bound(PdfLimit.DecodedStream);

        while (total < stated && inflater.Skip(stated - total) is > 0 and var skipped)
        {
            cancellationToken.ThrowIfCancellationRequested();
            total += skipped;
            _cost.Read += skipped;

            if (total > bound)
            {
                throw _budget.Guard.Refusal(PdfLimit.DecodedStream, $"The ICC profile of a PNG image decodes to more than {CountText.Bytes(bound)}.");
            }
        }

        return (read, total);
    }

    private void Report(PdfOperationCode code, string message) => _findings.Add(new ImageFinding(0, code, message));

    /// <summary>Gives the checksum of a chunk's type and content (PNG, annex D): the CRC-32 of zip files, a bit at a time, over 772 bytes at most.</summary>
    private static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;

        foreach (var value in bytes)
        {
            crc ^= value;

            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }

    private static PdfImageException Damaged(string what) => new(PdfImageFault.Damaged, $"The PNG file is damaged: {what}.");

    private static PdfImageException Unsupported(string what) => new(PdfImageFault.Unsupported, $"The PNG file {what}.");
}
