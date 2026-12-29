using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Reads the directories of a TIFF file (TIFF 6.0, and its technical note 2 for JPEG): a frame for each that is a page, its
/// strips or tiles each an image whose compressed data stays the file's.
/// </summary>
/// <remarks>
/// Directories, and the strips they name, can stand anywhere and in any order, the same one named twice among them. The
/// directories of a sound file do not overlap, so those that take more bytes in all than the file has end the walk. What is read or
/// written again, strips that lie over one another, one that two frames read otherwise or the tables JPEG strips share, is counted
/// against the file's budget.
/// </remarks>
internal sealed class TiffContainer
{
    private const int HeaderLength = 8;

    /// <summary>
    /// The most bytes the tables of a frame's JPEG strips take: every table a decoder keeps, four of quantization and eight of
    /// Huffman codes, takes under 3 KB, so no sound file reaches it.
    /// </summary>
    private const int MostTables = 64 * 1024;

    /// <summary>What a frame costs of the budget, beside its strips: its page, and what is reported of it.</summary>
    private const int PiecesOfFrame = 8;

    /// <summary>What a report says of data whose bits were in the other order.</summary>
    private const string BitsReversed = "the bits of each of its bytes are in the order PDF has them";

    /// <summary>
    /// The most bytes one of LZW or Deflate decodes to: 1,032 for the latter, and under 2,600 for the former, whose codes of 12
    /// bits stand for 3,839 at most. A size past it is not that of the data.
    /// </summary>
    private const int MostExpansion = 4096;

    /// <summary>
    /// How many bytes decoded for one of the file's are counted as the file's own, where the save decodes them: past what the
    /// samples of a photograph take, and what a blank page takes beyond it is counted as the file repeated.
    /// </summary>
    private const int UsualExpansion = 16;

    /// <summary>How much of the samples is decoded at once to check them.</summary>
    private const int CheckLength = 32 * 1024;

    /// <summary>What a strip or a tile counts for of what is read of the file, whatever it holds: where it is, and what it is.</summary>
    private const int BytesOfStrip = 256;

    /// <summary>What reading the file costs, a file refused included.</summary>
    private readonly ImageCost _cost;
    private readonly PdfFileSource _file;
    private readonly ImageCursor _cursor;
    private readonly ImagePieceBudget _budget;
    private readonly bool _strip;
    private readonly bool _rewrites;
    private readonly bool _check;
    private readonly CancellationToken _cancellationToken;
    private readonly List<ImageFinding> _findings;
    private readonly bool _little;
    private readonly List<ImageFrame> _frames = [];

    /// <summary>What the strips read are, by where they lie and what they are read as: two that are the same share it, and are read once.</summary>
    private readonly Dictionary<StripKey, Strip> _read = [];

    /// <summary>The data of the profiles read, by where they lie.</summary>
    private readonly Dictionary<(long Offset, long Length), ImagePieces> _profiles = new(SeededComparer.Instance);

    /// <summary>How many bytes of the file the data read lies in, each strip counted once.</summary>
    private long _claimed;

    /// <summary>How many bytes the strips read so far decode to, where the save decodes them.</summary>
    private long _decoded;

    /// <summary>Where the first directory starts.</summary>
    private long _first;

    private TiffContainer(
        PdfFileSource file, ImageCursor cursor, ImagePieceBudget budget, PdfImagePageOptions options, bool check, bool little, List<ImageFinding> findings, ImageCost cost, CancellationToken cancellationToken)
    {
        _cost = cost;
        _file = file;
        _check = check;
        _cancellationToken = cancellationToken;
        _cursor = cursor;
        _budget = budget;
        _strip = options.Metadata == PdfImageMetadataPolicy.Strip;
        _rewrites = options.AllowLosslessRewrites;
        _little = little;
        _findings = findings;
    }

    /// <summary>Tells a TIFF file, or a BigTIFF one, by its first four bytes.</summary>
    public static bool Matches(ReadOnlySpan<byte> start) =>
        start is [(byte)'I', (byte)'I', 42 or 43, 0, ..] or [(byte)'M', (byte)'M', 0, 42 or 43, ..];

    /// <summary>Reads the file <paramref name="cursor"/> walks.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cursor">What walks it.</param>
    /// <param name="budget">What its pieces are counted against.</param>
    /// <param name="options">Whether the metadata a JPEG strip can hold is left out of its data, and whether that can be written otherwise.</param>
    /// <param name="check">Whether samples the save decodes are decoded once here, so that those the data lacks are reported.</param>
    /// <param name="firstAlone">Whether the first frame that is a page ends the walk: the others are not looked at.</param>
    /// <param name="findings">Where what the pages take otherwise than the file says goes.</param>
    /// <param name="cost">Takes what reading the file costs, a file refused included.</param>
    /// <param name="cancellationToken">Cancels that decoding.</param>
    /// <returns>The file's frames, one at least.</returns>
    /// <exception cref="PdfImageException">No frame reads, or one is an image PDF cannot hold without decoding it.</exception>
    /// <exception cref="PdfLimitExceededException">The frames take more pieces than the guard.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static IReadOnlyList<ImageFrame> Read(
        PdfFileSource file, ImageCursor cursor, ImagePieceBudget budget, PdfImagePageOptions options, bool check, bool firstAlone, List<ImageFinding> findings, ImageCost cost, CancellationToken cancellationToken)
    {
        Span<byte> start = stackalloc byte[4];
        cursor.Position = 0;
        _ = cursor.TryRead(start);
        var little = start[0] == 'I';

        if (start[little ? 2 : 3] == 43)
        {
            throw new PdfImageException(PdfImageFault.Unsupported, "The TIFF file is a BigTIFF: save it as a TIFF of less than 4 GB.");
        }

        var container = new TiffContainer(file, cursor, budget, options, check, little, findings, cost, cancellationToken);
        container.Walk(firstAlone);
        return container._frames;
    }

    /// <summary>Walks the chain of directories, each seen once, and makes a frame of each that is a page, or of the first alone.</summary>
    private void Walk(bool firstAlone)
    {
        Span<byte> bytes = stackalloc byte[4];
        _cursor.Position = 4;

        if (!_cursor.TryRead(bytes))
        {
            throw Damaged("it ends before its first directory");
        }

        long next = _little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
        var left = _cursor.Length;
        var seen = new HashSet<int>(SeededComparer.Instance);
        TiffDirectory? first = null;
        PdfImageException? damage = null;
        var (skipped, damaged, lost) = (0, 0, 0);
        _first = next;
        string? cut = null;

        while (next != 0 && !(firstAlone && _frames.Count > 0))
        {
            if (!seen.Add(unchecked((int)next)))
            {
                cut = "its last directory names one already read as the next";
                break;
            }

            if (next < HeaderLength || TiffDirectory.Read(_cursor, _little, next, left) is not { } directory)
            {
                cut = "the next directory is not in the file whole";
                break;
            }

            left -= directory.Length;
            first ??= directory;

            if (directory.Next is { } following)
            {
                next = following;
            }
            else
            {
                (next, cut) = (0, "its last directory is cut before it says where the next is");
            }

            // A smaller copy of another frame, or the mask of one (NewSubfileType, or the older SubfileType).
            if ((directory.Number(TiffTag.NewSubfileType, 0) & 5) != 0 || directory.Number(TiffTag.SubfileType, 1) == 2)
            {
                skipped++;
                continue;
            }

            _budget.Take(PiecesOfFrame);

            try
            {
                _frames.Add(Frame(directory));
            }
            catch (PdfImageException refused) when (refused.Fault == PdfImageFault.Damaged)
            {
                // The other frames are pages all the same, as those before a cut are.
                damaged++;

                if (damage is null)
                {
                    (damage, lost) = (refused, _frames.Count + damaged + skipped);
                }
            }
            catch (PdfImageException refused) when (_frames.Count + damaged + skipped > 0 || next != 0)
            {
                throw new PdfImageException(
                    refused.Fault, string.Create(CultureInfo.InvariantCulture, $"{refused.Message} It is frame {_frames.Count + damaged + skipped + 1} of the file that is so."));
            }
        }

        if (first is null)
        {
            throw Damaged("it has no directory where its header says");
        }

        if (_frames.Count == 0 && damage is not null)
        {
            throw damage;
        }

        // A file of nothing but smaller copies is the image all the same, its first the largest as they are written.
        if (_frames.Count == 0)
        {
            _budget.Take(PiecesOfFrame);
            _frames.Add(Frame(first));
            skipped--;
        }

        if (skipped > 0 && !firstAlone)
        {
            _findings.Add(ImageFinding.OfFile(
                PdfOperationCode.ImageFramesSkipped,
                $"{CountText.Of(skipped, "frame", "frames")} of the TIFF file, which it says are smaller copies of another or a mask, became no page."));
        }

        if (damage is not null)
        {
            _findings.Add(ImageFinding.OfFile(
                PdfOperationCode.ImageDataTruncated,
                string.Create(CultureInfo.InvariantCulture, $"{CountText.Of(damaged, "frame", "frames")} of the TIFF file did not read and became no page. The first is frame {lost} of the file: {damage.Message}")));
        }

        if (cut is not null)
        {
            _findings.Add(ImageFinding.OfFile(
                PdfOperationCode.ImageDataTruncated,
                $"The TIFF file's frames end where {cut}: any after is lost."));
        }
    }

    /// <summary>Makes the frame <paramref name="directory"/> describes.</summary>
    private ImageFrame Frame(TiffDirectory directory)
    {
        var (width, height) = (directory.Number(TiffTag.ImageWidth, 0), directory.Number(TiffTag.ImageLength, 0));

        if (width is <= 0 or > int.MaxValue || height is <= 0 or > int.MaxValue)
        {
            throw Damaged("a directory gives no size an image has");
        }

        var samples = Samples(directory);
        var compression = (Compression)directory.Number(TiffTag.Compression, 1);
        var coding = Coding(directory, compression, samples) with
        {
            // A JPEG has an order of its own, whatever the frame says.
            Reversed = compression != Compression.Jpeg && directory.Number(TiffTag.FillOrder, 1) == 2,
        };
        var tiles = Tiles(directory, (int)width, (int)height, compression, coding);
        var ccitt = coding.Filter == "CCITTFaxDecode";

        return new ImageFrame
        {
            Width = (int)width,
            Height = (int)height,
            Tiles = tiles,
            Filter = coding.Filter,
            BitsPerComponent = samples.Bits,
            ColorSpace = samples.Space,
            Palette = samples.Palette,
            Profile = Profile(directory, samples.Palette is null ? samples.Count : 3),

            // White is 0 where PDF has it 1: the parameters of the CCITT filter say it of its data.
            Decode = samples.WhiteIsZero && !ccitt ? "[1 0]" : null,
            Orientation = directory.Number(TiffTag.Orientation, 1) is >= 1 and <= 8 and var orientation ? (int)orientation : 1,
            Resolution = Resolution(directory, out var aspect),
            PixelAspect = aspect,
            Version = samples.Bits == 16 ? 15 : 13,
        };
    }

    /// <summary>What a pixel is.</summary>
    /// <param name="Count">How many samples it has.</param>
    /// <param name="Bits">How many bits each has.</param>
    /// <param name="Space">The color space of the samples, or of the palette's colors.</param>
    /// <param name="WhiteIsZero">Whether a gray image counts from white.</param>
    /// <param name="Transformed">Whether the samples are the luminance and the chrominances of a color, which JPEG alone undoes.</param>
    /// <param name="Palette">The colors the samples are numbers of.</param>
    private readonly record struct Pixel(int Count, int Bits, string Space, bool WhiteIsZero, bool Transformed, byte[]? Palette);

    /// <summary>Reads what a pixel of <paramref name="directory"/>'s image is.</summary>
    /// <exception cref="PdfImageException">PDF has no image of such pixels, or not without decoding them.</exception>
    private Pixel Samples(TiffDirectory directory)
    {
        var count = directory.Number(TiffTag.SamplesPerPixel, 1);
        var photometric = directory.Number(TiffTag.PhotometricInterpretation, 0);

        var (colors, space) = photometric switch
        {
            0 or 1 => (1, "DeviceGray"),
            2 or 3 or 6 => (photometric == 3 ? 1 : 3, "DeviceRGB"),
            5 when directory.Number(TiffTag.InkSet, 1) == 1 => (4, "DeviceCMYK"),
            5 => throw Unsupported("has inks other than cyan, magenta, yellow and black"),
            _ => throw Unsupported(string.Create(CultureInfo.InvariantCulture, $"states its colors in a way PDF has no equivalent of (photometric interpretation {photometric})")),
        };

        if (count != colors)
        {
            throw count > colors
                ? Unsupported("holds samples beside its colors, a transparency most often, which one image of a page cannot")
                : Damaged("a frame has fewer samples a pixel than its colors need");
        }

        if (count > 1 && directory.Number(TiffTag.PlanarConfiguration, 1) != 1)
        {
            throw Unsupported("stores each of its colors apart");
        }

        Span<long> values = stackalloc long[4];
        values = values[..(int)count];
        var stated = directory.Numbers(TiffTag.BitsPerSample, values);
        var bits = stated == 0 ? 1 : values[0];

        if (bits is not (1 or 2 or 4 or 8 or 16) || values[..stated].ContainsAnyExcept(bits))
        {
            throw Unsupported("has samples of a width PDF does not have, or of several");
        }

        stated = directory.Numbers(TiffTag.SampleFormat, values);

        // Whole numbers without a sign, or of no stated kind.
        if (values[..stated].ContainsAnyExcept(1, 4))
        {
            throw Unsupported("has samples that are signed or floating-point numbers");
        }

        return new Pixel((int)count, (int)bits, space, photometric == 0, photometric == 6, photometric == 3 ? Palette(directory, (int)bits) : null);
    }

    /// <summary>Reads the colors of an image of <paramref name="bits"/> bits a pixel, its reds, its greens, then its blues.</summary>
    private static byte[] Palette(TiffDirectory directory, int bits)
    {
        if (bits > 8)
        {
            throw Unsupported("has a palette of more than 256 colors");
        }

        var colors = 1 << bits;
        var values = new long[colors * 3];

        if (directory.Numbers(TiffTag.ColorMap, values) < values.Length)
        {
            throw Damaged("a palette is missing or cut short");
        }

        // Colors are 16 bits wide; those of old writers, all below 256, are 8.
        var shift = values.AsSpan().ContainsAnyExceptInRange(0, 255) ? 8 : 0;
        var palette = new byte[values.Length];

        for (var i = 0; i < palette.Length; i++)
        {
            palette[i] = (byte)(values[(i % 3 * colors) + (i / 3)] >> shift);
        }

        return palette;
    }

    private enum Compression
    {
        None = 1,
        ModifiedHuffman = 2,
        Group3 = 3,
        Group4 = 4,
        Lzw = 5,
        OldJpeg = 6,
        Jpeg = 7,
        Deflate = 8,
        PackBits = 32773,
        OldDeflate = 32946,
    }

    /// <summary>How the data of a frame is read.</summary>
    /// <param name="Pixel">What a pixel is.</param>
    /// <param name="Filter">The filter that decodes it; null for samples given plain, which the save compresses.</param>
    /// <param name="Before">Its parameters up to the size of the tile, as the dictionary writes them; null for none.</param>
    /// <param name="Sized">Whether the parameters give that size, <c>/Columns</c>, and <c>/Rows</c> for a CCITT stream.</param>
    /// <param name="Tables">Where the tables of its JPEG strips lie, from the marker that begins a JPEG up to the one that ends it.</param>
    /// <param name="Differenced">Whether the samples given plain are, in the file, each the difference with the one before.</param>
    /// <param name="Reversed">Whether the bits of each byte are in the other order (<c>FillOrder</c> 2).</param>
    private readonly record struct Decoding(
        Pixel Pixel, string? Filter = null, string? Before = null, bool Sized = false, (long Offset, long Length) Tables = default, bool Differenced = false, bool Reversed = false)
    {
        /// <summary>Gives the parameters of a tile of <paramref name="width"/> by <paramref name="height"/>.</summary>
        public string? Parameters(int width, int height) =>
            Before is null ? null
            : !Sized ? $"<<{Before}>>"
            : string.Create(CultureInfo.InvariantCulture, $"<<{Before}/Columns {width}{(Filter == "CCITTFaxDecode" ? $"/Rows {height}" : string.Empty)}>>");
    }

    /// <summary>Tells which filter decodes the strips of <paramref name="directory"/>, and under which parameters.</summary>
    /// <exception cref="PdfImageException">None does.</exception>
    private Decoding Coding(TiffDirectory directory, Compression compression, Pixel pixel)
    {
        if (pixel.Transformed && compression is not (Compression.Jpeg or Compression.OldJpeg))
        {
            throw Unsupported("holds luminance and chrominances outside a JPEG");
        }

        switch (compression)
        {
            case Compression.ModifiedHuffman or Compression.Group3 or Compression.Group4:
                if (pixel is not { Count: 1, Bits: 1, Palette: null })
                {
                    throw Unsupported("codes as a fax an image that is not black and white");
                }

                var kind = compression switch
                {
                    Compression.Group4 => "/K -1",
                    Compression.ModifiedHuffman => "/K 0/EncodedByteAlign true",
                    _ => (directory.Number(TiffTag.T4Options, 0) & 1) != 0 ? "/K 1" : "/K 0",
                };

                // The rows of a strip are counted, where a stream of PDF ends with a code unless told; and a frame that counts
                // from black would print as its negative.
                return new Decoding(pixel, "CCITTFaxDecode", $"{kind}/EndOfBlock false{(pixel.WhiteIsZero ? string.Empty : "/BlackIs1 true")}", Sized: true);

            case Compression.Lzw or Compression.Deflate or Compression.OldDeflate:
                var filter = compression == Compression.Lzw ? "LZWDecode" : "FlateDecode";

                var predictor = directory.Number(TiffTag.Predictor, 1);

                return predictor switch
                {
                    // PDF has the most significant byte first.
                    1 or 2 when pixel.Bits == 16 && _little => new Decoding(pixel, Differenced: predictor == 2),
                    1 => new Decoding(pixel, filter),
                    2 => new Decoding(pixel, filter, string.Create(CultureInfo.InvariantCulture, $"/Predictor 2/Colors {pixel.Count}/BitsPerComponent {pixel.Bits}"), Sized: true),
                    _ => throw Unsupported("uses a predictor PDF does not have"),
                };

            case Compression.PackBits:
                return pixel.Bits == 16 && _little
                    ? throw Unsupported("has samples of 16 bits, their least significant byte first, compressed with PackBits")
                    : new Decoding(pixel, "RunLengthDecode");

            case Compression.Jpeg:
                if (pixel.Bits != 8 || pixel.Palette is not null)
                {
                    throw Unsupported("holds a JPEG of other than 8 bits a color");
                }

                // DCTDecode takes three components for a transformed color unless told, and four for inks.
                return new Decoding(pixel, "DCTDecode", pixel is { Count: 3, Transformed: false } ? "/ColorTransform 0" : null, Tables: Tables(directory));

            case Compression.None:
                return new Decoding(pixel);

            case Compression.OldJpeg:
                throw Unsupported("holds a JPEG in the form TIFF 6.0 first had, which its writers never agreed on");

            default:
                throw Unsupported(string.Create(CultureInfo.InvariantCulture, $"is compressed in a way PDF has no filter for (compression {(long)compression})"));
        }
    }

    /// <summary>Finds the tables the JPEG strips of a frame share, with the marker that begins them; none where each has its own.</summary>
    private (long Offset, long Length) Tables(TiffDirectory directory)
    {
        if (directory.BytesOf(TiffTag.JpegTables) is not { } tables)
        {
            return default;
        }

        Span<byte> marker = stackalloc byte[2];
        _cursor.Position = tables.Offset;

        if (tables.Length is < 4 or > MostTables || tables.Offset > _cursor.Length - tables.Length || !_cursor.TryRead(marker) || !marker.SequenceEqual(JpegStart))
        {
            throw Damaged("the tables of its JPEG strips are damaged");
        }

        _cursor.Position = tables.Offset + tables.Length - 2;
        _ = _cursor.TryRead(marker);
        var length = tables.Length - (marker is [0xFF, 0xD9] ? 2 : 0);
        return length > 2 ? (tables.Offset, length) : default;
    }

    private static ReadOnlySpan<byte> JpegStart => [0xFF, 0xD8];

    /// <summary>Reads the strips or the tiles of <paramref name="directory"/>, those the file holds nothing of left out and reported.</summary>
    private List<ImageTile> Tiles(TiffDirectory directory, int width, int height, Compression compression, Decoding coding)
    {
        var tiled = directory.CountOf(TiffTag.TileOffsets) > 0;
        var (across, down) = ((long)width, directory.Number(tiled ? TiffTag.TileLength : TiffTag.RowsPerStrip, uint.MaxValue));

        if (tiled)
        {
            across = directory.Number(TiffTag.TileWidth, 0);

            if (across is <= 0 or > int.MaxValue || down is <= 0 or > int.MaxValue)
            {
                throw Damaged("a frame gives its tiles no size");
            }
        }
        else if (down <= 0)
        {
            down = height;
        }

        var columns = ((width - 1) / across) + 1;
        var rows = ((height - 1) / down) + 1;
        var (starts, lengths) = tiled ? (TiffTag.TileOffsets, TiffTag.TileByteCounts) : (TiffTag.StripOffsets, TiffTag.StripByteCounts);
        var stated = directory.CountOf(starts);

        if (stated == 0)
        {
            throw Damaged("a frame does not say where its data is");
        }

        // Both within an int, so their product within a long. Counted before anything is held for them.
        var needed = columns * rows;
        var stands = Math.Min(needed, stated);
        _budget.Take(stands);
        _cost.Read += stands * BytesOfStrip;

        // A value takes a byte at least, so that a number of them past the file's end costs nothing.
        var count = (int)Math.Min(stands, _cursor.Length);
        var offsets = new long[count];
        var sizes = new long[count];
        var read = directory.Numbers(starts, offsets);
        _ = directory.Numbers(lengths, sizes); // One not read stays 0, and its strip missing.

        // The one strip of an old writer that did not say how long it is: what follows it before its end decodes nothing.
        if (read == 1 && sizes[0] == 0)
        {
            sizes[0] = Until(offsets[0], directory) - offsets[0];
        }

        var tiles = new List<ImageTile>(read);
        var missing = needed - read;
        string? rewritten = null;
        var leftOut = 0L;
        var stripped = new HashSet<ImagePieces>();

        for (var i = 0; i < read; i++)
        {
            var (offset, length) = (offsets[i], sizes[i]);
            var held = Math.Min(length, _cursor.Length - offset);
            var (x, y) = (i % columns * across, i / columns * down);
            var (tileWidth, tileHeight) = ((int)across, tiled ? (int)down : (int)Math.Min(down, height - y));
            var strip = offset < HeaderLength || held <= 0 ? default : Data(offset, held, compression, coding, tileWidth, tileHeight);

            if (strip.Data is null)
            {
                missing++;
                continue;
            }

            missing += held < length || strip.Cut ? 1 : 0;
            rewritten ??= strip.Rewritten;
            leftOut += strip.LeftOut > 0 && strip.Data is ImagePieces pieces && stripped.Add(pieces) ? strip.LeftOut : 0;

            // A JPEG says its own size, and the last of a frame can hold rows past it; plain samples cut short hold fewer.
            (tileWidth, tileHeight) = strip.Width > 0 ? (strip.Width, strip.Height) : (tileWidth, tileHeight);
            var parameters = strip.Subsampled ? null : coding.Parameters(tileWidth, tileHeight);

            if (compression == Compression.Group3 && StartsWithEndOfLine(offset, held, coding.Reversed))
            {
                parameters = $"<</EndOfLine true{parameters.AsSpan(2)}";
            }

            tiles.Add(new ImageTile(x, y, tileWidth, tileHeight, strip.Data, parameters));
        }

        if (tiles.Count == 0)
        {
            throw Damaged("the data of a frame is not in the file, or does not read");
        }

        if (missing > 0)
        {
            _findings.Add(new ImageFinding(
                _frames.Count,
                PdfOperationCode.ImageDataTruncated,
                $"The TIFF file does not hold all of the frame's data: {CountText.Of(missing, "strip or tile is", "strips or tiles are")} cut short, damaged or missing. The page is blank where nothing is left of one; the rest of one cut short is blank, black or gray, by how it is coded and by the viewer."));
        }

        if (rewritten is not null)
        {
            _findings.Add(new ImageFinding(
                _frames.Count,
                PdfOperationCode.ImageRewritten,
                $"The TIFF frame's data is written otherwise than its file has it, without loss: {rewritten}."));
        }

        if (leftOut > 0)
        {
            _findings.Add(new ImageFinding(
                _frames.Count,
                PdfOperationCode.ImageMetadataStripped,
                $"{CountText.Bytes(leftOut)} of the JPEG strips of the TIFF frame that its pixels do not need, their metadata, were left out of the images' streams."));
        }

        if (stated > needed)
        {
            _findings.Add(new ImageFinding(
                _frames.Count,
                PdfOperationCode.ImageDataTruncated,
                $"A frame of the TIFF file has {CountText.Of(stated - needed, "strip or tile", "strips or tiles")} past the size it says it has: the page holds that size alone."));
        }

        return tiles;
    }

    /// <summary>
    /// Gives where the strip at <paramref name="offset"/> ends at the latest, its length not said: at the next directory the
    /// walk knows of, or with the file.
    /// </summary>
    private long Until(long offset, TiffDirectory directory)
    {
        var end = _cursor.Length;

        foreach (var at in (ReadOnlySpan<long>)[_first, directory.Offset, directory.Next ?? 0])
        {
            end = at > offset ? Math.Min(end, at) : end;
        }

        return end;
    }

    /// <summary>What a strip read is.</summary>
    /// <param name="Data">Its data; none where it is a JPEG that does not read, or holds too little for its size.</param>
    /// <param name="Width">How many columns it has, where its frame does not say: a JPEG, or plain samples; 0 otherwise.</param>
    /// <param name="Height">How many rows it has then.</param>
    /// <param name="Subsampled">
    /// Whether a JPEG holds fewer samples of its second color than of its first, as chrominances are and red, green and blue never:
    /// the frame that says the latter is wrong.
    /// </param>
    /// <param name="LeftOut">How many of its bytes were left out as metadata.</param>
    /// <param name="Rewritten">How its data differs from the file's otherwise, as a report says it; null where it does not.</param>
    /// <param name="Cut">Whether its plain samples end before its last row does.</param>
    private readonly record struct Strip(
        ImageData Data, int Width = 0, int Height = 0, bool Subsampled = false, long LeftOut = 0, string? Rewritten = null, bool Cut = false);

    /// <summary>What two strips that are read alike have in common.</summary>
    /// <param name="Offset">Where the strip starts.</param>
    /// <param name="Length">How long it is.</param>
    /// <param name="Compression">How it is compressed.</param>
    /// <param name="Rows">The shape of its rows, where its samples are given plain; how many samples a pixel has alone otherwise.</param>
    /// <param name="Height">How many rows it has, where its samples are given plain.</param>
    /// <param name="Tables">Where the tables of its JPEG lie, and how long they are.</param>
    /// <param name="Reversed">Whether its bytes have their bits in the other order.</param>
    /// <param name="Differenced">Whether its samples are differences.</param>
    private readonly record struct StripKey(
        long Offset, long Length, Compression Compression, SampleRows Rows, int Height, (long, long) Tables, bool Reversed, bool Differenced)
    {
        /// <summary>Hashes the numbers through the seed of the process, the file having chosen them.</summary>
        public override int GetHashCode() => HashCode.Combine(
            Offset, Length, Compression, HashCode.Combine(Rows.Columns, Rows.Colors, Rows.BitsPerComponent, Rows.Indexed), Height, Tables, Reversed, Differenced);
    }

    /// <summary>Gives what the strip of <paramref name="length"/> bytes at <paramref name="offset"/> is.</summary>
    /// <param name="offset">Where it starts.</param>
    /// <param name="length">How long it is.</param>
    /// <param name="compression">How it is compressed.</param>
    /// <param name="coding">How it is read.</param>
    /// <param name="width">How many columns its frame gives it.</param>
    /// <param name="height">How many rows its frame gives it.</param>
    private Strip Data(long offset, long length, Compression compression, Decoding coding, int width, int height)
    {
        var plain = coding.Filter is null;
        var pixel = coding.Pixel;
        var rows = plain ? new SampleRows(width, pixel.Count, pixel.Bits, pixel.Palette is not null) : new SampleRows(0, pixel.Count, 0);
        var key = new StripKey(offset, length, compression, rows, plain ? height : 0, coding.Tables, coding.Reversed, coding.Differenced);

        if (_read.TryGetValue(key, out var known))
        {
            return known;
        }

        Claim(length);

        var data = new ImagePieces(_budget, paid: 1);
        var strip = new Strip(data);

        if (plain)
        {
            strip = Samples(offset, length, compression, coding, data, width, height);
            _read.Add(key, strip);
            return strip;
        }

        switch (compression)
        {
            case Compression.Jpeg:
                strip = JpegStrip(offset, length, coding.Pixel.Count, out _) is { } read
                    ? read with
                    {
                        Data = data,
                        LeftOut = Splice(offset, length, coding, data),
                        Rewritten = Rewrite(coding.Tables.Length > 0, "the tables its JPEG strips share are in each"),
                    }
                    : default;

                break;
            case Compression.PackBits:
                strip = strip with { Rewritten = Rewrite(Unpad(offset, length, coding.Reversed, data), "its PackBits data is without the bytes that do nothing, which end that of PDF") };
                break;
            default:
                RefuseOldLzw(offset, compression, coding.Reversed);

                data.Add(offset, length);
                break;
        }

        if (coding.Reversed)
        {
            strip = strip with
            {
                Data = new ImageComputedData(data.Length, data, file => new BitReversedStream(new ImagePieceStream(file, data))),
                Rewritten = Rewrite(true, strip.Rewritten is { } also ? $"{also}, and {BitsReversed}" : BitsReversed),
            };
        }

        _read.Add(key, strip);
        return strip;
    }

    /// <summary>Refuses a strip of the LZW whose codes start from the low bits of a byte: its first, which clears the table, is told by it.</summary>
    private void RefuseOldLzw(long offset, Compression compression, bool reversed)
    {
        Span<byte> start = stackalloc byte[2];
        _cursor.Position = offset;

        if (compression != Compression.Lzw || !_cursor.TryRead(start))
        {
            return;
        }

        if (reversed)
        {
            BitReversedStream.Reverse(start);
        }

        if (start[0] == 0 && (start[1] & 1) != 0)
        {
            throw Unsupported("is compressed with the LZW of TIFF 5.0, its codes in the reverse order of bits");
        }
    }

    /// <summary>
    /// Gives the plain samples of the strip at <paramref name="offset"/>, made as the save reads them: those the file does not
    /// compress, and those of 16 bits it has in the other order of bytes.
    /// </summary>
    /// <returns>The strip: the rows it holds whole where it is not compressed, none where its data cannot hold its size.</returns>
    private Strip Samples(long offset, long length, Compression compression, Decoding coding, ImagePieces data, int width, int height)
    {
        var pixel = coding.Pixel;
        var rows = new SampleRows(width, pixel.Count, pixel.Bits, pixel.Palette is not null);
        var wide = pixel.Bits == 16 && _little;
        var kept = compression == Compression.None ? (int)Math.Min(height, length / rows.Length) : height;

        if (kept == 0 || (compression != Compression.None && height > length * MostExpansion / rows.Length))
        {
            return default;
        }

        var made = rows.Length * kept;
        _budget.Decode(made);

        _decoded += made;

        // Of the whole file, so that strips naming the same bytes have the usual once, and one wrong length costs the others none.
        if (_decoded - (_cursor.Length * UsualExpansion) is > 0 and var over)
        {
            _budget.Repeat(Math.Min(made, over));
        }

        RefuseOldLzw(offset, compression, coding.Reversed);
        data.Add(offset, compression == Compression.None ? made : length);

        Stream Open(PdfFileSource file) => wide ? new WideSampleStream(Decoded(file), rows, made, coding.Differenced) : Decoded(file);

        Stream Decoded(PdfFileSource file)
        {
            return compression switch
            {
                Compression.None => Stored(),
                Compression.Lzw => new LzwStream(Stored()),
                _ => new InflatedStream(Stored, made),
            };

            Stream Stored()
            {
                Stream pieces = new ImagePieceStream(file, data);
                return coding.Reversed ? new BitReversedStream(pieces) : pieces;
            }
        }

        var how = wide ? "its samples of 16 bits have their most significant byte first, and are compressed with Flate" : "its samples, which are not compressed, are compressed with Flate";

        return new Strip(
            ImageComputedData.OfSamples(rows, kept, data, Open),
            width,
            kept,
            Rewritten: Rewrite(true, coding.Reversed ? $"{how}, and {BitsReversed}" : how),
            Cut: kept < height || (_check && compression != Compression.None && !IsWhole(Decoded(_file), made)));
    }

    /// <summary>Tells whether <paramref name="samples"/>, which this closes, go on for <paramref name="length"/> bytes: what the zeros put after them do not say.</summary>
    /// <exception cref="OperationCanceledException">The caller canceled.</exception>
    private bool IsWhole(Stream samples, long length)
    {
        using (samples)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(CheckLength);

            try
            {
                while (length > 0 && samples.Read(buffer) is > 0 and var read)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    length -= read;
                    _cost.Read += read;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            return length <= 0;
        }
    }

    /// <summary>Gives <paramref name="how"/> where data is <paramref name="rewritten"/>; null where it is not.</summary>
    /// <exception cref="PdfImageException">It is, and the caller allows no rewrite.</exception>
    private string? Rewrite(bool rewritten, string how) =>
        !rewritten ? null
        : _rewrites ? how
        : throw new PdfImageException(
            PdfImageFault.RewriteRefused, $"The TIFF file cannot be held in a PDF as it is, and {nameof(PdfImagePageOptions)}.{nameof(PdfImagePageOptions.AllowLosslessRewrites)} is false: {how} once written.");

    /// <summary>
    /// Counts <paramref name="length"/> bytes of the file taken by one more piece of data. The pieces of a sound file take no more
    /// than it has; past that they lie over one another, a strip whose length is wrong or not stated among them most often, and what they take
    /// is counted as the file repeated.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The budget has less left.</exception>
    private void Claim(long length)
    {
        _claimed += length;

        if (_claimed > _cursor.Length)
        {
            var again = Math.Min(length, _claimed - _cursor.Length);
            _budget.Repeat(again);
            _cost.Read += again;
            _cost.Again += again;
        }
    }

    /// <summary>
    /// Adds the strip to <paramref name="data"/> without the bytes PackBits passes over, 128, which end the data of
    /// <c>RunLengthDecode</c>, and with one after the last run, which it asks for.
    /// </summary>
    /// <returns>Whether it had any before its last byte, which is the one asked for.</returns>
    private bool Unpad(long offset, long length, bool reversed, ImagePieces data)
    {
        var (at, kept, end) = (offset, offset, offset + length);
        var padded = false;

        while (at < end)
        {
            _cursor.Position = at;
            var run = _cursor.ReadByte();
            run = reversed ? BitReversedStream.Reversed(run) : run;

            if (run == 128)
            {
                padded |= at < end - 1;
                data.Add(kept, at - kept);
                kept = ++at;
                continue;
            }

            // As many bytes as said and one more, or one repeated.
            at += run < 128 ? run + 2 : 2;
        }

        data.Add(kept, end - kept);
        data.Write([reversed ? BitReversedStream.Reversed(128) : (byte)128]);
        return padded;
    }

    /// <summary>Whether a strip starts with an end-of-line code, eleven zeros at least then a one: writers can leave them all out.</summary>
    private bool StartsWithEndOfLine(long offset, long length, bool reversed)
    {
        Span<byte> start = stackalloc byte[4];
        start = start[..(int)Math.Min(start.Length, length)];
        _cursor.Position = offset;
        _ = _cursor.TryRead(start);

        if (reversed)
        {
            BitReversedStream.Reverse(start);
        }

        return start is [0, > 0 and < 32, ..] or [0, 0, > 0, ..] or [0, 0, 0, > 0, ..];
    }

    /// <summary>
    /// Adds to <paramref name="data"/> the JPEG a strip is once the tables it shares are put in it, after its first marker.
    /// </summary>
    /// <returns>How many bytes were left out as metadata.</returns>
    private long Splice(long offset, long length, Decoding coding, ImagePieces data)
    {
        if (coding.Tables.Length > 0)
        {
            _budget.Repeat(coding.Tables.Length);
            data.Add(coding.Tables.Offset, coding.Tables.Length);
        }
        else
        {
            data.Add(offset, 2);
        }

        var kept = offset + 2;

        if (_strip)
        {
            _ = JpegStrip(offset, length, coding.Pixel.Count, out kept, data);
        }

        data.Add(kept, offset + length - kept);
        return coding.Tables.Length + length - (coding.Tables.Length > 0 ? 2 : 0) - data.Length;
    }

    /// <summary>
    /// Reads the markers of the JPEG at <paramref name="offset"/> up to its scan, for its size: each moves the walk past itself.
    /// Null where they do not read, or say an image that is not its frame's.
    /// </summary>
    /// <param name="offset">Where the JPEG starts.</param>
    /// <param name="length">How long it is.</param>
    /// <param name="components">How many components it must have.</param>
    /// <param name="kept">Where the bytes not yet in <paramref name="leftOut"/> start.</param>
    /// <param name="leftOut">Where what stands before the scan goes, its metadata left out; none to read the size alone.</param>
    private Strip? JpegStrip(long offset, long length, int components, out long kept, ImagePieces? leftOut = null)
    {
        Span<byte> bytes = stackalloc byte[6 + (3 * 4)];
        var end = offset + length;
        var at = offset + 2;
        Strip? size = null;
        kept = at;
        _cursor.Position = offset;

        if (!_cursor.TryRead(bytes[..2]) || !bytes[..2].SequenceEqual(JpegStart))
        {
            return null;
        }

        while (true)
        {
            _cursor.Position = at;

            if (at > end - 4 || _cursor.ReadByte() != 0xFF)
            {
                return null;
            }

            var marker = _cursor.ReadByte();

            // A byte that fills.
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            if (marker == 0xDA)
            {
                return size;
            }

            if (!_cursor.TryReadUInt16(out var segment) || segment < 2)
            {
                return null;
            }

            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                // Its precision, its rows, its columns, how many components, then for each its name, its sampling and its table.
                bytes = bytes[..(6 + (3 * components))];

                if (segment < 2 + bytes.Length || !_cursor.TryRead(bytes))
                {
                    return null;
                }

                if (marker > 0xC2 || bytes[0] != 8)
                {
                    throw Unsupported("holds a JPEG that is neither baseline nor progressive, of 8 bits a color");
                }

                var (width, height) = ((bytes[3] << 8) | bytes[4], (bytes[1] << 8) | bytes[2]);

                if (bytes[5] != components || width == 0 || height == 0)
                {
                    return null;
                }

                size = new Strip(default, width, height, components == 3 && bytes[7] != bytes[10]);
            }

            // Comments and what applications write, but for the segment that says how the colors are coded.
            if (leftOut is not null && marker is 0xFE or (>= 0xE0 and <= 0xEF and not 0xEE))
            {
                leftOut.Add(kept, at - kept);
                kept = at + 2 + segment;
            }

            at += 2 + segment;
        }
    }

    private static ImageResolution? Resolution(TiffDirectory directory, out double aspect)
    {
        var (x, y) = (directory.Fraction(TiffTag.XResolution), directory.Fraction(TiffTag.YResolution));
        var unit = directory.Number(TiffTag.ResolutionUnit, 2);

        // Without a unit, the two give the shape of a pixel alone.
        aspect = unit == 1 && x > 0 && y > 0 ? x.Value / y.Value : 1;

        // One axis stated alone is taken for both.
        return (x ?? y, y ?? x, unit) switch
        {
            ({ } across, { } down, 2) => new ImageResolution(across, down),
            ({ } across, { } down, 3) => ImageResolution.PerCentimeter(across, down),
            _ => null,
        };
    }

    private IccProfile? Profile(TiffDirectory directory, int components)
    {
        if (directory.BytesOf(TiffTag.IccProfile) is not { } place)
        {
            return null;
        }

        var why = "it goes past the end of the file";

        if (place.Offset <= _cursor.Length - place.Length)
        {
            if (!_profiles.TryGetValue(place, out var data))
            {
                Claim(place.Length);
                data = new ImagePieces(_budget);
                data.Add(place.Offset, place.Length);
                _profiles.Add(place, data);
            }

            Span<byte> header = stackalloc byte[IccProfile.HeaderLength];
            header = header[..(int)Math.Min(header.Length, place.Length)];
            _cursor.Position = place.Offset;
            _ = _cursor.TryRead(header);

            if (IccProfile.Read(header, data, data.Length, components, out why) is { } profile)
            {
                return profile;
            }
        }

        _findings.Add(new ImageFinding(
            _frames.Count,
            PdfOperationCode.ImageColorProfileIgnored,
            $"The image's ICC profile was not used: {why}. The image was given the device color space of its components."));
        return null;
    }

    private static PdfImageException Damaged(string what) => new(PdfImageFault.Damaged, $"The TIFF file is damaged: {what}.");

    private static PdfImageException Unsupported(string what) =>
        new(PdfImageFault.Unsupported, $"The TIFF file {what}, which PDF cannot hold as it is and the library does not decode.");
}
