using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// Writes the PDF file around the frames of an image file, a page each: its objects' text in memory, the image's data left where
/// it lies (<see cref="ImageDocumentSource"/>).
/// </summary>
internal sealed class ImageDocumentBuilder
{
    private readonly ArrayBufferWriter<byte> _text = new();
    private readonly ImagePieceBudget _budget;
    private readonly List<ImageDocumentSegment> _segments = [];
    private readonly List<long> _objects = [];
    private readonly List<int> _pages = [];

    /// <summary>The numbers of the profiles written, by their data: frames that share one share its object.</summary>
    private readonly Dictionary<ImagePieces, int> _profiles = [];

    /// <summary>The numbers of the palettes written, by the color space each is.</summary>
    private readonly Dictionary<string, int> _palettes = new(StringComparer.Ordinal);

    /// <summary>
    /// The numbers of the images written, by what their dictionaries say and their data: the strips a file names several times, on
    /// one page or on many, are one image drawn many times.
    /// </summary>
    private readonly Dictionary<ImageKey, int> _images = [];

    /// <summary>The data written, which an image of another dictionary has written again.</summary>
    private readonly HashSet<ImagePieces> _written = [];

    /// <summary>The computed data written.</summary>
    private readonly HashSet<ImageComputedData> _computed = [];

    /// <summary>The file's length so far.</summary>
    private long _length;

    /// <summary>Where the text not yet in a segment starts in <see cref="_text"/>, a byte a character.</summary>
    private int _textStart;

    /// <summary>Gets how many bytes of the images written are decoded each time the document is read.</summary>
    public long Decoded { get; private set; }

    /// <summary>Gets how many bytes are written around the image's data.</summary>
    public long Around => _text.WrittenCount;

    /// <summary>Gets how many bytes of the images are written again, for an image whose dictionary says otherwise.</summary>
    public long Again { get; private set; }

    private long Position => _length + _text.WrittenCount - _textStart;

    /// <summary>Starts a file of <paramref name="version"/>, ten times its value, whose images are counted against <paramref name="budget"/>.</summary>
    public ImageDocumentBuilder(int version, ImagePieceBudget budget)
    {
        _budget = budget;
        Write($"%PDF-{PdfVersionRequirements.Format(version)}\n");

        // The catalog and the page tree are written last, once the pages are known.
        _objects.Add(0);
        _objects.Add(0);
    }

    /// <summary>Adds the page of <paramref name="frame"/>, laid out as <paramref name="geometry"/> says.</summary>
    /// <exception cref="PdfLimitExceededException">Its images write more of the file again than the budget has left.</exception>
    public void AddPage(ImageFrame frame, ImagePageGeometry geometry)
    {
        var unit = geometry.UserUnit > 1 ? string.Create(CultureInfo.InvariantCulture, $"/UserUnit {geometry.UserUnit}") : string.Empty;

        // What the dictionaries of all its images say.
        var shared = string.Concat(
        [
            Entry("/ColorSpace", ColorSpace(frame)),
            Entry("/BitsPerComponent ", frame.BitsPerComponent?.ToString(CultureInfo.InvariantCulture)),
            Entry("/Decode", frame.Decode),
            Entry("/SMaskInData ", frame.SoftMaskInData == 0 ? null : frame.SoftMaskInData.ToString(CultureInfo.InvariantCulture)),
            Entry("/Mask", frame.ColorKey),
            Entry("/SMask", SoftMask(frame)),
            Entry("/Filter/", frame.Filter),
        ]);

        // The images of the page, by their numbers, in the order it first draws them.
        var names = new Dictionary<int, int>(SeededComparer.Instance);
        var images = new int[frame.Tiles.Count];

        for (var i = 0; i < images.Length; i++)
        {
            ref var name = ref CollectionsMarshal.GetValueRefOrAddDefault(names, Image(frame.Tiles[i], shared), out var known);
            name = known ? name : names.Count - 1;
            images[i] = name;
        }

        Begin();
        _pages.Add(_objects.Count);
        Write($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {geometry.Width:0.####} {geometry.Height:0.####}]{unit}/Resources<</XObject<<");

        foreach (var (number, name) in names)
        {
            Write($"{(name > 0 ? " " : string.Empty)}/Im{name} {number} 0 R");
        }

        Write($">>>>/Contents {_objects.Count + 1} 0 R>>");
        End();

        var drawing = Drawing(frame, geometry, images);
        Begin();
        Write($"<</Length {drawing.Length}>>\nstream\n{drawing}\nendstream");
        End();
    }

    /// <summary>
    /// Gives the color space of <paramref name="frame"/>'s images, as their dictionaries write it, its profile and its palette
    /// written where no page before had them; null where the data says it.
    /// </summary>
    private string? ColorSpace(ImageFrame frame)
    {
        var space = frame.ColorSpace is { } name ? $"/{name}" : null;

        if (frame.Profile is { } icc)
        {
            if (!_profiles.TryGetValue(icc.Data, out var number))
            {
                Begin();
                _profiles.Add(icc.Data, number = _objects.Count);
                Write($"<</N {icc.Components}/Alternate/{frame.ColorSpace}{Entry("/Filter/", icc.Filter)}");
                WriteData(icc.Data);
                End();
            }

            space = string.Create(CultureInfo.InvariantCulture, $"[/ICCBased {number} 0 R]");
        }

        if (frame.Palette is not { } palette)
        {
            return space;
        }

        var indexed = string.Create(CultureInfo.InvariantCulture, $"[/Indexed{space} {(palette.Length / 3) - 1}<{Convert.ToHexString(palette)}>]");

        if (!_palettes.TryGetValue(indexed, out var written))
        {
            Begin();
            _palettes.Add(indexed, written = _objects.Count);
            Write($"{indexed}");
            End();
        }

        return string.Create(CultureInfo.InvariantCulture, $" {written} 0 R");
    }

    /// <summary>Writes how opaque the pixels of <paramref name="frame"/> are, and gives the reference to it; null where they all are.</summary>
    private string? SoftMask(ImageFrame frame)
    {
        if (frame.SoftMask is not { } opacity)
        {
            return null;
        }

        Begin();
        var number = _objects.Count;
        Write($"<</Type/XObject/Subtype/Image/Width {frame.Width}/Height {frame.Height}/ColorSpace/DeviceGray/BitsPerComponent {opacity.BitsPerComponent}");
        WriteData(opacity.Data);
        End();
        return string.Create(CultureInfo.InvariantCulture, $" {number} 0 R");
    }

    /// <summary>Gives what draws the page: each tile where it stands, within the frame where one goes past it.</summary>
    private static string Drawing(ImageFrame frame, ImagePageGeometry geometry, int[] images)
    {
        var (a, b, c, d, e, f) = geometry.Matrix();
        var drawing = new StringBuilder();
        var past = false;

        foreach (var tile in frame.Tiles)
        {
            past |= tile.X + tile.Width > frame.Width || tile.Y + tile.Height > frame.Height;
        }

        if (past)
        {
            var (x, y) = ((geometry.Width - geometry.ImageWidth) / 2, (geometry.Height - geometry.ImageHeight) / 2);
            _ = drawing.Append(CultureInfo.InvariantCulture, $"q {x:0.####} {y:0.####} {geometry.ImageWidth:0.####} {geometry.ImageHeight:0.####} re W n\n");
        }

        for (var i = 0; i < images.Length; i++)
        {
            // The tile's own unit square within the frame's, whose top row is the first the file stores.
            var tile = frame.Tiles[i];
            var (across, down) = ((double)tile.Width / frame.Width, (double)tile.Height / frame.Height);
            var (x, y) = ((double)tile.X / frame.Width, 1 - ((double)(tile.Y + tile.Height) / frame.Height));
            _ = drawing.Append(CultureInfo.InvariantCulture, $"{(i > 0 ? "\n" : string.Empty)}q {across * a:0.####} {across * b:0.####} {down * c:0.####} {down * d:0.####} {(x * a) + (y * c) + e:0.####} {(x * b) + (y * d) + f:0.####} cm /Im{images[i]} Do Q");
        }

        return (past ? drawing.Append("\nQ") : drawing).ToString();
    }

    /// <summary>Gives an entry of a dictionary; nothing where it has no value.</summary>
    private static string Entry(string key, string? value) => value is null ? string.Empty : key + value;

    /// <summary>
    /// Gives the number of the image <paramref name="tile"/> is, its dictionary saying <paramref name="shared"/> as those of its
    /// page do, written where none before is the same.
    /// </summary>
    private int Image(ImageTile tile, string shared)
    {
        ref var number = ref CollectionsMarshal.GetValueRefOrAddDefault(_images, new ImageKey(shared, tile.Width, tile.Height, tile.DecodeParms, tile.Data.Value), out var known);

        if (known)
        {
            return number;
        }

        switch (tile.Data)
        {
            case ImagePieces pieces when !_written.Add(pieces):
                _budget.Repeat(tile.Data.Length);
                _budget.Take(pieces.Count);
                Again += tile.Data.Length;
                break;
            case ImageComputedData computed when !_computed.Add(computed):
                _budget.Repeat(tile.Data.Length);
                Again += tile.Data.Length;
                _budget.Take(computed.Source.Count); // Each is read again, and hashed again.
                break;
        }

        Begin();
        number = _objects.Count;
        Write($"<</Type/XObject/Subtype/Image/Width {tile.Width}/Height {tile.Height}{shared}{Entry("/DecodeParms", tile.DecodeParms)}");
        WriteData(tile.Data);
        End();
        return number;
    }

    /// <summary>Ends the file, and gives its bytes over those of <paramref name="file"/>, which the source given owns.</summary>
    /// <param name="file">The image file.</param>
    /// <param name="identity">
    /// A hash of what was written around the image, of where in its file the data lies and of that file's length, which tells one
    /// reading of a file from another: the text alone says how long the data of each image is, and not which data it is.
    /// </param>
    public ImageDocumentSource Build(PdfFileSource file, out UInt128 identity)
    {
        _objects[0] = Position;
        Write($"1 0 obj\n<</Type/Catalog/Pages 2 0 R>>");
        End();
        _objects[1] = Position;
        Write($"2 0 obj\n<</Type/Pages/Count {_pages.Count}/Kids[");

        foreach (var page in _pages)
        {
            Write($"{page} 0 R ");
        }

        Write($"]>>");
        End();

        // The end of the file is searched for its trailer: blanks keep that search off data that is made to be read.
        if (_segments.Exists(segment => segment.Origin == ImageSegmentOrigin.Computed))
        {
            _text.GetSpan(PdfFileReader.TailSearchLength)[..PdfFileReader.TailSearchLength].Fill((byte)' ');
            _text.Advance(PdfFileReader.TailSearchLength);
            Write($"\n");
        }

        var table = Position;
        Write($"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");

        foreach (var offset in _objects)
        {
            Write($"{offset:D10} 00000 n \n");
        }

        Write($"trailer\n<</Size {_objects.Count + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF\n");
        Flush();

        var text = _text.WrittenMemory;
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        BinaryPrimitives.WriteInt64LittleEndian(digest, file.Length);
        hash.AppendData(digest[..sizeof(long)]);
        hash.AppendData(text.Span);

        foreach (var segment in _segments)
        {
            AppendPlace(hash, segment.Start, segment.Offset);

            if (segment.Data is { } made)
            {
                AppendSource(hash, made.Source);
            }
        }

        _ = hash.GetHashAndReset(digest);
        identity = BinaryPrimitives.ReadUInt128LittleEndian(digest);
        return new ImageDocumentSource(file, text, [.. _segments], _length);
    }

    private static void AppendSource(IncrementalHash hash, ImagePieces source)
    {
        for (var i = 0; i < source.Count; i++)
        {
            var (offset, length, written) = source[i];
            AppendPlace(hash, length, offset);
            hash.AppendData((written ?? []).AsSpan());
        }
    }

    private static void AppendPlace(IncrementalHash hash, long first, long second)
    {
        Span<byte> place = stackalloc byte[2 * sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(place, first);
        BinaryPrimitives.WriteInt64LittleEndian(place[sizeof(long)..], second);
        hash.AppendData(place);
    }

    private void Begin()
    {
        _objects.Add(Position);
        Write($"{_objects.Count} 0 obj\n");
    }

    private void End() => Write($"\nendobj\n");

    /// <summary>Ends the dictionary of a stream whose data is <paramref name="data"/>, and writes it.</summary>
    /// <exception cref="PdfImageException">The data is longer than a stream the library writes.</exception>
    private void WriteData(ImageData data)
    {
        var length = data.Length;

        if (length > int.MaxValue)
        {
            throw new PdfImageException(PdfImageFault.Unsupported, "The image's data is 2 GiB long or more, past what one stream of a document the library writes holds.");
        }

        Write($"/Length {length}>>\nstream\n");

        if (data is ImageComputedData made)
        {
            Flush();
            _segments.Add(new ImageDocumentSegment(_length, ImageSegmentOrigin.Computed, 0, made));
            _length += length;

            // Encoded, it is written as it is, as what is copied is.
            Decoded += made.Samples is null ? 0 : length;
        }
        else if (data is ImagePieces stretches)
        {
            WritePieces(stretches);
        }

        Write($"\nendstream");
    }

    private void WritePieces(ImagePieces pieces)
    {
        for (var i = 0; i < pieces.Count; i++)
        {
            var (offset, length, written) = pieces[i];

            if (written is not null)
            {
                _text.Write(written);
                continue;
            }

            Flush();
            _segments.Add(new ImageDocumentSegment(_length, ImageSegmentOrigin.File, offset));
            _length += length;
        }
    }

    private void Write(FormattableString text) => _ = Encoding.ASCII.GetBytes(text.ToString(CultureInfo.InvariantCulture), _text);

    /// <summary>Puts the text written since the last segment in one of its own.</summary>
    private void Flush()
    {
        if (_text.WrittenCount > _textStart)
        {
            _segments.Add(new ImageDocumentSegment(_length, ImageSegmentOrigin.Text, _textStart));
            _length = Position;
            _textStart = _text.WrittenCount;
        }
    }

    /// <summary>What two tiles that are one image have in common.</summary>
    /// <param name="Shared">The entries of the frame's images that are the same for each.</param>
    /// <param name="Width">The width of the image.</param>
    /// <param name="Height">Its height.</param>
    /// <param name="DecodeParms">The parameters of its filter.</param>
    /// <param name="Data">Its data.</param>
    private readonly record struct ImageKey(string Shared, int Width, int Height, string? DecodeParms, object? Data)
    {
        /// <summary>Hashes the numbers through the seed of the process, the file having chosen them.</summary>
        public override int GetHashCode() => HashCode.Combine(Shared, Width, Height, DecodeParms, Data);
    }
}
