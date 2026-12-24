using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Reads the markers of a JPEG file (ISO/IEC 10918-1, annex B) up to its first scan: its size, its components, its density,
/// its orientation and its color profile. The coded data is not read, but where the metadata is stripped: some can stand between
/// two scans, and what follows the image goes with it.
/// </summary>
/// <remarks>
/// Each marker moves the walk forward, a segment's length counted from its own start, so the walk ends by the file's length. A
/// segment is at most 65,535 bytes long, which bounds what is held of one.
/// </remarks>
internal sealed class JpegContainer
{
    private const int App0 = 0xE0;
    private const int App1 = 0xE1;
    private const int App2 = 0xE2;
    private const int App14 = 0xEE;
    private const int App15 = 0xEF;
    private const int Comment = 0xFE;
    private const int StartOfImage = 0xD8;
    private const int EndOfImage = 0xD9;
    private const int StartOfScan = 0xDA;
    private const int Hierarchical = 0xDE;
    private const int HuffmanTable = 0xC4;
    private const int QuantizationTable = 0xDB;
    private const int RestartInterval = 0xDD;

    /// <summary>The longest signature a segment's content is told by, <c>ICC_PROFILE</c> with its zero and its two counters.</summary>
    private const int LongestSignature = 14;

    /// <summary>How long a JFIF segment is without its thumbnail, its marker included.</summary>
    private const int JfifLength = 18;

    private readonly ImageCursor _cursor;
    private readonly ImagePieceBudget _budget;
    private readonly bool _strip;
    private readonly ImagePieces _data;
    private readonly (long Offset, int Length)[] _profile = new (long, int)[256];

    private int _width;
    private int _height;
    private int _components;
    private bool _progressive;
    private bool _namedRgb;
    private bool _jfif;
    private bool _adobe;
    private ImageResolution? _density;
    private double _aspect = 1;
    private ExifData? _exif;
    private int _profileCount;
    private bool _profileBroken;

    /// <summary>Whether the file ends before its image does: known of a file whose coded data was walked.</summary>
    private bool _truncated;

    /// <summary>Where the stretch of the file kept, not yet among the pieces, starts.</summary>
    private long _kept;

    private JpegContainer(ImageCursor cursor, ImagePieceBudget budget, bool strip)
    {
        _cursor = cursor;
        _budget = budget;
        _strip = strip;
        _data = new ImagePieces(budget);
    }

    /// <summary>Tells a JPEG file by its first three bytes.</summary>
    public static bool Matches(ReadOnlySpan<byte> start) => start is [0xFF, StartOfImage, 0xFF, ..];

    /// <summary>Reads the file <paramref name="cursor"/> walks.</summary>
    /// <param name="cursor">The file.</param>
    /// <param name="budget">What its pieces are counted against.</param>
    /// <param name="strip">Whether its metadata is left out of the image's data.</param>
    /// <param name="findings">Where what the page takes otherwise than the file says goes.</param>
    /// <returns>The file's one frame.</returns>
    /// <exception cref="PdfImageException">The headers are damaged, or the coding is one <c>DCTDecode</c> does not decode.</exception>
    public static ImageFrame Read(ImageCursor cursor, ImagePieceBudget budget, bool strip, List<ImageFinding> findings)
    {
        var container = new JpegContainer(cursor, budget, strip);
        container.Walk();
        return container.Frame(findings);
    }

    /// <summary>Walks the segments up to the first scan, then, where the metadata is stripped, the coded data.</summary>
    private void Walk()
    {
        _cursor.Position = 2;
        var end = 2L;

        while (true)
        {
            var marker = NextMarker();
            var start = _cursor.Position - 2;

            if (marker is < 0 or EndOfImage)
            {
                throw Damaged("it ends before its first scan");
            }

            // Bytes between two segments decode nothing: the rest of one whose length is too short, or what fills.
            if (_strip && start > end)
            {
                LeaveOut(end, start);
            }

            end = start + 2;

            // A marker with no segment: a restart, the start of an image, or one reserved for arithmetic coding.
            if (IsBare(marker))
            {
                continue;
            }

            var read = _cursor.TryReadUInt16(out var length);
            var metadata = IsMetadata(marker);

            // Decoders take a segment of metadata whose length counts less than itself for an empty one.
            if (read && length < 2 && metadata)
            {
                length = 2;
            }

            if (!read || length < 2 || length - 2 > _cursor.Left)
            {
                throw Damaged(string.Create(CultureInfo.InvariantCulture, $"the segment at offset {start} runs past its end"));
            }

            var content = _cursor.Position;
            end = content + length - 2;

            if (marker == StartOfScan)
            {
                if (_components == 0)
                {
                    throw Damaged("its first scan comes before its frame header");
                }

                if (_strip)
                {
                    _cursor.Position = end;
                    WalkScans();
                }
                else
                {
                    _data.Add(0, _cursor.Length);
                }

                return;
            }

            if (IsFrame(marker))
            {
                ReadFrame(marker, length - 2);
            }
            else if (marker == Hierarchical)
            {
                throw Unsupported("is hierarchical");
            }
            else if (metadata)
            {
                ReadApplication(marker, start, content, length - 2);
            }

            _cursor.Position = end;
        }
    }

    /// <summary>
    /// Walks the coded data from the first scan's to the end of the image, and leaves out the metadata between two scans and
    /// what follows the image: a second one, a film, padding.
    /// </summary>
    /// <remarks>
    /// Damaged data can hold the code of any marker, and a decoder finds its way again at the next restart: nothing is refused
    /// here, and a segment is one only where another marker follows it. Anything else is data, and stays.
    /// </remarks>
    private void WalkScans()
    {
        while (true)
        {
            var marker = NextMarker();
            var position = _cursor.Position;

            if (marker is < 0 or EndOfImage)
            {
                _truncated = marker < 0;
                _data.Add(_kept, position - _kept);
                return;
            }

            // A scan's header is followed by its data, not by a marker: its few bytes are walked as data.
            if (!IsMetadata(marker) && marker is not (HuffmanTable or QuantizationTable or RestartInterval))
            {
                continue;
            }

            // The look ahead starts where the walk goes on from, so that what it holds serves the next ones.
            var sized = _cursor.TryReadUInt16(out var length) && length >= 2;
            _cursor.Position = position;

            if (sized && _cursor.IsMarker(position + length))
            {
                if (IsMetadata(marker))
                {
                    LeaveOut(position - 2, position + length);
                }

                _cursor.Position = position + length;
            }
        }
    }

    /// <summary>Whether <paramref name="marker"/> stands alone, with no length and no content after it.</summary>
    private static bool IsBare(int marker) => marker is 0x01 or (>= 0xD0 and <= StartOfImage);

    /// <summary>Whether <paramref name="marker"/> starts an application's segment or a comment.</summary>
    private static bool IsMetadata(int marker) => marker is (>= App0 and <= App15) or Comment;

    /// <summary>
    /// Goes to the next marker and past its code, over the coded data and whatever else stands before it: a marker is a byte
    /// 255 followed by a code other than 0, which stands for a byte 255 of the data, and 255, which fills.
    /// </summary>
    /// <returns>The code; -1 at the end of the file.</returns>
    private int NextMarker()
    {
        while (_cursor.SkipPast(0xFF))
        {
            int code;

            do
            {
                code = _cursor.ReadByte();
            }
            while (code == 0xFF);

            if (code != 0)
            {
                return code;
            }
        }

        return -1;
    }

    /// <summary>Whether <paramref name="marker"/> starts a frame header: SOF0 to SOF15, but for the three codes that are no SOF, and JPEG-LS's.</summary>
    private static bool IsFrame(int marker) => marker is (>= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) or 0xF7;

    private void ReadFrame(int marker, int length)
    {
        switch (marker)
        {
            case 0xC0 or 0xC1 or 0xC2:
                break;
            case 0xC3:
                throw Unsupported("is lossless (SOF3)");
            case 0xF7:
                throw Unsupported("is a JPEG-LS image");
            case >= 0xC9 and <= 0xCB:
                throw Unsupported("is arithmetic-coded");
            default:
                throw Unsupported("is hierarchical");
        }

        // A second frame header is none a sequential or progressive file has: the first is the image's.
        if (_components != 0)
        {
            return;
        }

        Span<byte> header = stackalloc byte[6];

        if (length < header.Length || !_cursor.TryRead(header))
        {
            throw Damaged("its frame header is cut short");
        }

        var components = header[5];
        Span<byte> parameters = stackalloc byte[4 * 3];

        if (header[0] != 8)
        {
            throw Unsupported(string.Create(CultureInfo.InvariantCulture, $"has {header[0]} bits a component, and DCTDecode takes 8"));
        }

        if (components is not (1 or 3 or 4))
        {
            throw Unsupported(string.Create(CultureInfo.InvariantCulture, $"has {components} components, and a page's image has 1, 3 or 4"));
        }

        parameters = parameters[..(3 * components)];

        if (length < header.Length + parameters.Length || !_cursor.TryRead(parameters))
        {
            throw Damaged("its frame header is cut short");
        }

        _height = BinaryPrimitives.ReadUInt16BigEndian(header[1..]);
        _width = BinaryPrimitives.ReadUInt16BigEndian(header[3..]);

        if (_width == 0)
        {
            throw Damaged("its frame header gives no width");
        }

        if (_height == 0)
        {
            throw Unsupported("gives its height after its first scan (DNL)");
        }

        _components = components;
        _progressive = marker == 0xC2;
        _namedRgb = components == 3 && parameters[0] == 'R' && parameters[3] == 'G' && parameters[6] == 'B';
    }

    /// <summary>Reads an application segment or a comment of the headers, and leaves it out of the data where it is metadata to strip.</summary>
    private void ReadApplication(int marker, long start, long content, int length)
    {
        Span<byte> signature = stackalloc byte[LongestSignature];
        signature = signature[..Math.Min(length, LongestSignature)];

        // The segment lies within the file: its bytes are there unless the source gives fewer than its length.
        if (!_cursor.TryRead(signature))
        {
            throw Damaged("it ended before its length");
        }

        switch (marker)
        {
            case App0 when length >= 14 && signature.StartsWith("JFIF\0"u8):
                ReadJfif(signature);

                // The segment can hold a thumbnail: a smaller copy of the picture, which can show what an edit removed.
                if (_strip && length > 14)
                {
                    LeaveOut(start, content + length);
                    var bare = new byte[JfifLength];
                    bare[0] = 0xFF;
                    bare[1] = App0;
                    bare[3] = JfifLength - 2;
                    signature[..12].CopyTo(bare.AsSpan(4));
                    _data.Write(bare);
                }

                return;

            case App1 when _exif is null && signature.StartsWith("Exif\0"u8) && length > 6:
                var segment = ArrayPool<byte>.Shared.Rent(length - 6);

                try
                {
                    _cursor.Position = content + 6;

                    if (_cursor.TryRead(segment.AsSpan(0, length - 6)))
                    {
                        _exif = ExifData.Read(segment.AsSpan(0, length - 6));
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(segment);
                }

                break;

            case App2 when length >= 14 && signature.StartsWith("ICC_PROFILE\0"u8):
                ReadProfile(signature[12], signature[13], content + 14, length - 14);
                return;

            case App14 when length >= 12 && signature.StartsWith("Adobe"u8):
                _adobe = true;
                return;
        }

        if (_strip)
        {
            LeaveOut(start, content + length);
        }
    }

    private void ReadJfif(ReadOnlySpan<byte> segment)
    {
        if (_jfif)
        {
            return;
        }

        _jfif = true;
        double x = BinaryPrimitives.ReadUInt16BigEndian(segment[8..]);
        double y = BinaryPrimitives.ReadUInt16BigEndian(segment[10..]);

        switch (segment[7])
        {
            // The pixels' shape alone, not a resolution: as many columns as rows an inch for a square.
            case 0 when x > 0 && y > 0:
                _aspect = x / y;
                break;
            case 1:
                _density = new ImageResolution(x, y);
                break;
            case 2:
                _density = ImageResolution.PerCentimeter(x, y);
                break;
        }
    }

    /// <summary>Records one piece of the color profile, <paramref name="number"/> of <paramref name="count"/>, counted from 1.</summary>
    private void ReadProfile(int number, int count, long offset, int length)
    {
        if (number == 0 || number > count || (_profileCount != 0 && _profileCount != count) || _profile[number].Offset != 0)
        {
            _profileBroken = true;
            return;
        }

        _profileCount = count;
        _profile[number] = (offset, length);
    }

    /// <summary>Leaves out of the data the segment from <paramref name="start"/> to <paramref name="end"/>.</summary>
    private void LeaveOut(long start, long end)
    {
        _data.Add(_kept, start - _kept);
        _kept = end;
    }

    private ImageFrame Frame(List<ImageFinding> findings)
    {
        if (_truncated)
        {
            findings.Add(new ImageFinding(
                0,
                PdfOperationCode.ImageDataTruncated,
                "The JPEG file ends before its image does: what it holds of it was carried."));
        }

        var resolution = _density is { IsPlausible: true } ? _density : _exif?.Resolution ?? _density;

        return new ImageFrame
        {
            Width = _width,
            Height = _height,
            Filter = "DCTDecode",

            // Components named R, G and B in a file with neither marker are RGB, as the decoders in use take them, where
            // DCTDecode takes three components for a transformed color unless told.
            Tiles = ImageTile.Whole(_width, _height, _data, _namedRgb && !_jfif && !_adobe ? "<</ColorTransform 0>>" : null),
            BitsPerComponent = 8,
            ColorSpace = _components switch { 1 => "DeviceGray", 3 => "DeviceRGB", _ => "DeviceCMYK" },
            Profile = Profile(findings),

            // Adobe's applications store the inks inverted, and say so by their marker alone.
            Decode = _components == 4 && _adobe ? "[1 0 1 0 1 0 1 0]" : null,
            Orientation = _exif?.Orientation ?? 1,
            Resolution = resolution,
            PixelAspect = _aspect,
            Version = _progressive ? 13 : 12,
        };
    }

    private IccProfile? Profile(List<ImageFinding> findings)
    {
        if (_profileCount == 0 && !_profileBroken)
        {
            return null;
        }

        var why = "a piece of it is missing";
        IccProfile? profile = null;

        if (!_profileBroken)
        {
            var data = new ImagePieces(_budget);
            var whole = true;

            for (var i = 1; i <= _profileCount; i++)
            {
                whole &= _profile[i].Offset != 0;
                data.Add(_profile[i].Offset, _profile[i].Length);
            }

            if (whole)
            {
                Span<byte> header = stackalloc byte[IccProfile.HeaderLength];
                profile = IccProfile.Read(header[..Start(data, header)], data, data.Length, _components, out why);
            }
        }

        if (profile is null)
        {
            findings.Add(new ImageFinding(
                0,
                PdfOperationCode.ImageColorProfileIgnored,
                $"The image's ICC profile was not used: {why}. The image was given the device color space of its components."));
        }

        return profile;
    }

    /// <summary>Reads the first bytes of <paramref name="data"/> into <paramref name="start"/>, across its pieces.</summary>
    /// <returns>How many were read.</returns>
    private int Start(ImagePieces data, Span<byte> start)
    {
        var read = 0;

        for (var i = 0; i < data.Count && read < start.Length; i++)
        {
            var (offset, length, _) = data[i];
            var count = (int)Math.Min(length, start.Length - read);
            _cursor.Position = offset;

            if (!_cursor.TryRead(start.Slice(read, count)))
            {
                break;
            }

            read += count;
        }

        return read;
    }

    private static PdfImageException Damaged(string what) => new(PdfImageFault.Damaged, $"The JPEG file is damaged: {what}.");

    private static PdfImageException Unsupported(string what) =>
        new(PdfImageFault.Unsupported, $"The JPEG file {what}: a page takes a baseline or progressive JPEG of 8 bits a component, and the image is never decoded to make another of it.");
}
