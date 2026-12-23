using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The bytes of a PDF file written around an image: the text of its objects, held in memory, and between them the image's data,
/// read from its file where it lies. The document over it reads as one opened from a file, and what copies its pages copies the
/// image a piece at a time.
/// </summary>
/// <param name="file">The image file, which this source owns.</param>
/// <param name="text">The text of the objects, one piece after another.</param>
/// <param name="segments">
/// The stretches the PDF file is made of, in order: where each starts, and where its bytes lie, in the image file or, past
/// <c>-1</c> and complemented, in <paramref name="text"/>.
/// </param>
/// <param name="length">The PDF file's length.</param>
internal sealed class ImageDocumentSource(PdfFileSource file, ReadOnlyMemory<byte> text, (long Start, long Offset)[] segments, long length) : PdfFileSource
{
    /// <inheritdoc/>
    public override long Length => length;

    /// <summary>Gets the path of the image file, which a save must not write over.</summary>
    internal override string? FilePath => file.FilePath;

    /// <inheritdoc/>
    /// <remarks>A read stops where its segment does, and the reader asks again for the rest.</remarks>
    public override int Read(long offset, Span<byte> buffer)
    {
        var (at, left) = Locate(offset);
        var part = buffer[..(int)Math.Min(buffer.Length, left)];

        if (at >= 0)
        {
            return file.Read(at, part);
        }

        text.Span.Slice((int)~at, part.Length).CopyTo(part);
        return part.Length;
    }

    /// <inheritdoc/>
    private protected override bool TryGetMemory(long offset, int length, out ReadOnlyMemory<byte> memory)
    {
        var (at, left) = Locate(offset);

        if (length > left)
        {
            memory = default;
            return false;
        }

        if (at >= 0)
        {
            return file.TryLend(at, length, out memory);
        }

        memory = text.Slice((int)~at, length);
        return true;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            file.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Finds where the byte at <paramref name="offset"/> lies, and how many follow it there, itself counted.</summary>
    private (long At, long Left) Locate(long offset)
    {
        var (low, high) = (0, segments.Length - 1);

        while (low < high)
        {
            var middle = (low + high + 1) / 2;

            if (segments[middle].Start <= offset)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        var (start, at) = segments[low];
        var into = offset - start;
        var end = low + 1 < segments.Length ? segments[low + 1].Start : length;
        return (at >= 0 ? at + into : ~(~at + into), end - offset);
    }
}
