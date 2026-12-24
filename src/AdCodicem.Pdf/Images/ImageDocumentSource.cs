using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The bytes of a PDF file written around an image: the text of its objects, held in memory, and between them the image's data,
/// read from its file where it lies, or made of it as it is read. The document over it reads as one opened from a file, and what
/// copies its pages copies the image a piece at a time.
/// </summary>
/// <param name="file">The image file, which this source owns.</param>
/// <param name="text">The text of the objects, one piece after another.</param>
/// <param name="segments">The stretches the PDF file is made of, in order.</param>
/// <param name="length">The PDF file's length.</param>
internal sealed class ImageDocumentSource(PdfFileSource file, ReadOnlyMemory<byte> text, ImageDocumentSegment[] segments, long length) : PdfFileSource
{
    /// <summary>
    /// How much computed data is held open at once: as many images as the window an object is read through can hold whole, 8 KB of
    /// some 150 bytes each at least. Fewer, and the data of small ones is made again for each object read before it.
    /// </summary>
    private const int MostRead = 64;

    /// <summary>The computed data open, the last read last.</summary>
    private readonly List<ComputedReading> _reading = [];

    /// <inheritdoc/>
    public override long Length => length;

    /// <summary>Gets the path of the image file, which a save must not write over.</summary>
    internal override string? FilePath => file.FilePath;

    /// <inheritdoc/>
    /// <remarks>A read stops where its segment does, and the reader asks again for the rest.</remarks>
    public override int Read(long offset, Span<byte> buffer)
    {
        var (index, into, left) = Locate(offset);
        var part = buffer[..(int)Math.Min(buffer.Length, left)];

        switch (segments[index].Origin)
        {
            case ImageSegmentOrigin.File:
                return file.Read(segments[index].Offset + into, part);
            case ImageSegmentOrigin.Computed:
                return ReadComputed(index, into, part);
            default:
                text.Span.Slice((int)(segments[index].Offset + into), part.Length).CopyTo(part);
                return part.Length;
        }
    }

    /// <inheritdoc/>
    internal override SampleRows? SamplesAt(long offset)
    {
        var (index, into, _) = Locate(offset);
        return into == 0 ? segments[index].Data?.Samples : null;
    }

    /// <inheritdoc/>
    private protected override bool TryGetMemory(long offset, int length, out ReadOnlyMemory<byte> memory)
    {
        var (index, into, left) = Locate(offset);
        var (_, origin, start, _) = segments[index];

        if (length > left || origin == ImageSegmentOrigin.Computed)
        {
            memory = default;
            return false;
        }

        if (origin == ImageSegmentOrigin.File)
        {
            return file.TryLend(start + into, length, out memory);
        }

        memory = text.Slice((int)(start + into), length);
        return true;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var reading in _reading)
            {
                reading.Dispose();
            }

            _reading.Clear();
            file.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Reads computed data from <paramref name="offset"/> on, from what is open of it or else opened now.</summary>
    private int ReadComputed(int index, long offset, Span<byte> buffer)
    {
        var at = _reading.Count - 1;

        while (at >= 0 && _reading[at].Segment != index)
        {
            at--;
        }

        var reading = at >= 0 ? _reading[at] : new ComputedReading(index, segments[index].Data!, file);

        if (at >= 0)
        {
            _reading.RemoveAt(at);
        }
        else if (_reading.Count == MostRead)
        {
            _reading[0].Dispose();
            _reading.RemoveAt(0);
        }

        // Last in line to be closed, and held before it is read: a file that fails under it leaves nothing open past this source.
        _reading.Add(reading);
        return reading.Read(offset, buffer);
    }

    /// <summary>Finds the segment the byte at <paramref name="offset"/> lies in, how far into it, and how many follow it there, itself counted.</summary>
    private (int Index, long Into, long Left) Locate(long offset)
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

        var end = low + 1 < segments.Length ? segments[low + 1].Start : length;
        return (low, offset - segments[low].Start, end - offset);
    }
}
