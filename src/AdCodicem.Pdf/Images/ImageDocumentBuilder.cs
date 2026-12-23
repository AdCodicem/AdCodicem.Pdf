using System.Globalization;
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
    private readonly StringBuilder _text = new();
    private readonly List<(long Start, long Offset)> _segments = [];
    private readonly List<long> _objects = [];
    private readonly List<int> _pages = [];

    /// <summary>The file's length so far.</summary>
    private long _length;

    /// <summary>Where the text not yet in a segment starts in <see cref="_text"/>, whose characters are all one byte.</summary>
    private int _textStart;

    private long Position => _length + _text.Length - _textStart;

    /// <summary>Starts a file of <paramref name="version"/>, ten times its value.</summary>
    public ImageDocumentBuilder(int version)
    {
        Write($"%PDF-{PdfVersionRequirements.Format(version)}\n");

        // The catalog and the page tree are written last, once the pages are known.
        _objects.Add(0);
        _objects.Add(0);
    }

    /// <summary>Adds the page of <paramref name="frame"/>, laid out as <paramref name="geometry"/> says.</summary>
    public void AddPage(ImageFrame frame, ImagePageGeometry geometry)
    {
        var page = _objects.Count + 1;
        var (content, image, profile) = (page + 1, page + 2, page + 3);
        var (a, b, c, d, e, f) = geometry.Matrix();
        var unit = geometry.UserUnit > 1 ? string.Create(CultureInfo.InvariantCulture, $"/UserUnit {geometry.UserUnit}") : string.Empty;
        _pages.Add(page);

        Begin();
        Write($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {geometry.Width:0.####} {geometry.Height:0.####}]{unit}/Resources<</XObject<</Im0 {image} 0 R>>>>/Contents {content} 0 R>>");
        End();

        var drawing = string.Create(CultureInfo.InvariantCulture, $"q {a:0.####} {b:0.####} {c:0.####} {d:0.####} {e:0.####} {f:0.####} cm /Im0 Do Q");
        Begin();
        Write($"<</Length {drawing.Length}>>\nstream\n{drawing}\nendstream");
        End();

        Begin();
        Write($"<</Type/XObject/Subtype/Image/Width {frame.Width}/Height {frame.Height}");

        if (frame.Profile is { } colors)
        {
            Write($"/ColorSpace[/ICCBased {profile} 0 R]");
        }
        else if (frame.ColorSpace is { } space)
        {
            Write($"/ColorSpace/{space}");
        }

        if (frame.BitsPerComponent is { } bits)
        {
            Write($"/BitsPerComponent {bits}");
        }

        if (frame.Decode is { } decode)
        {
            Write($"/Decode{decode}");
        }

        if (frame.SoftMaskInData != 0)
        {
            Write($"/SMaskInData {frame.SoftMaskInData}");
        }

        Write($"/Filter/{frame.Filter}");

        if (frame.DecodeParms is { } parameters)
        {
            Write($"/DecodeParms{parameters}");
        }

        WriteData(frame.Data);
        End();

        if (frame.Profile is { } icc)
        {
            Begin();
            Write($"<</N {icc.Components}/Alternate/{frame.ColorSpace}");
            WriteData(icc.Data);
            End();
        }
    }

    /// <summary>Ends the file, and gives its bytes over those of <paramref name="file"/>, which the source given owns.</summary>
    /// <param name="file">The image file.</param>
    /// <param name="identity">A hash of what was written around the image, which tells one reading of a file from another.</param>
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

        var table = Position;
        Write($"xref\n0 {_objects.Count + 1}\n0000000000 65535 f \n");

        foreach (var offset in _objects)
        {
            Write($"{offset:D10} 00000 n \n");
        }

        Write($"trailer\n<</Size {_objects.Count + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF\n");
        Flush();

        var text = Encoding.Latin1.GetBytes(_text.ToString());
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(text, digest);
        identity = System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(digest);
        return new ImageDocumentSource(file, text, [.. _segments], _length);
    }

    private void Begin()
    {
        _objects.Add(Position);
        Write($"{_objects.Count} 0 obj\n");
    }

    private void End() => Write($"\nendobj\n");

    /// <summary>Ends the dictionary of a stream whose data is <paramref name="data"/>, and writes it.</summary>
    /// <exception cref="PdfImageException">The data is longer than a stream the library writes.</exception>
    private void WriteData(ImagePieces data)
    {
        if (data.Length > int.MaxValue)
        {
            throw new PdfImageException(PdfImageFault.Unsupported, "The image's data is 2 GiB long or more, past what one stream of a document the library writes holds.");
        }

        Write($"/Length {data.Length}>>\nstream\n");

        for (var i = 0; i < data.Count; i++)
        {
            var (offset, length, written) = data[i];

            if (written is not null)
            {
                _ = _text.Append(Encoding.Latin1.GetString(written));
                continue;
            }

            Flush();
            _segments.Add((_length, offset));
            _length += length;
        }

        Write($"\nendstream");
    }

    private void Write(FormattableString text) => _ = _text.Append(text.ToString(CultureInfo.InvariantCulture));

    /// <summary>Puts the text written since the last segment in one of its own.</summary>
    private void Flush()
    {
        if (_text.Length > _textStart)
        {
            _segments.Add((_length, ~(long)_textStart));
            _length = Position;
            _textStart = _text.Length;
        }
    }
}
