using System.Buffers;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The colors or the opacity of a PNG image as plain samples, a row made at a time: the passes of an interlaced image put
/// together, and the opacity told from the colors.
/// </summary>
/// <remarks>
/// The seven passes of an interlaced image are read side by side, each from an inflater of its own that goes past those before
/// it: the data is inflated about twice in all, and a row of each pass is held in place of the image.
/// </remarks>
internal sealed class PngSamples : ForwardStream
{
    private readonly PngImage _image;
    private readonly byte[]? _opacities;
    private readonly bool _opacity;
    private readonly PngRows[] _passes;
    private readonly int _length;
    private byte[] _pixels;
    private byte[] _samples;
    private int _row;
    private int _given;

    private PngSamples(PdfFileSource file, PngImage image, SampleRows rows, bool opacity, byte[]? opacities)
    {
        _image = image;
        _opacity = opacity;
        _opacities = opacities;
        _length = checked((int)rows.Length);
        _given = _length;
        _pixels = image.Interlaced ? ArrayPool<byte>.Shared.Rent(checked((int)image.Row)) : [];
        _samples = ArrayPool<byte>.Shared.Rent(_length);
        _passes = new PngRows[image.Passes.Length];

        for (var i = 0; i < _passes.Length; i++)
        {
            _passes[i] = new PngRows(file, image, image.Passes[i]);
        }
    }

    /// <summary>Gives the colors of <paramref name="image"/>, without its opacity where it has one.</summary>
    /// <param name="image">The image.</param>
    /// <param name="alpha">Whether the last sample of each pixel is its opacity.</param>
    /// <param name="indexed">Whether the samples are the indexes of a palette.</param>
    public static ImageComputedData Colors(PngImage image, bool alpha, bool indexed)
    {
        var rows = new SampleRows(image.Width, image.Channels - (alpha ? 1 : 0), image.Bits, indexed);
        return ImageComputedData.OfSamples(rows, image.Height, image.Data, file => new PngSamples(file, image, rows, opacity: false, opacities: null));
    }

    /// <summary>Gives the opacity of <paramref name="image"/>, the last sample of each of its pixels.</summary>
    public static ImageComputedData Opacity(PngImage image)
    {
        var rows = new SampleRows(image.Width, 1, image.Bits);
        return ImageComputedData.OfSamples(rows, image.Height, image.Data, file => new PngSamples(file, image, rows, opacity: true, opacities: null));
    }

    /// <summary>Gives the opacity of <paramref name="image"/>, whose pixels index <paramref name="opacities"/>, opaque past their end.</summary>
    public static ImageComputedData Opacity(PngImage image, byte[] opacities)
    {
        var rows = new SampleRows(image.Width, 1, 8);
        return ImageComputedData.OfSamples(rows, image.Height, image.Data, file => new PngSamples(file, image, rows, opacity: true, opacities));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var read = 0;

        // As many rows as fit: an image a pixel wide would otherwise cost what is around a read for each of its bytes.
        while (read < buffer.Length)
        {
            if (_given == _length)
            {
                if (_row == _image.Height)
                {
                    break;
                }

                MakeRow();
                _row++;
                _given = 0;
            }

            var count = Math.Min(buffer.Length - read, _length - _given);
            _samples.AsSpan(_given, count).CopyTo(buffer[read..]);
            _given += count;
            read += count;
        }

        return read;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && _samples.Length > 0)
        {
            foreach (var pass in _passes)
            {
                pass.Dispose();
            }

            if (_pixels.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(_pixels);
            }

            ArrayPool<byte>.Shared.Return(_samples);
            (_pixels, _samples) = ([], []);
        }

        base.Dispose(disposing);
    }

    private void MakeRow()
    {
        var pixels = Pixels();
        var samples = _samples.AsSpan(0, _length);

        if (_opacities is { } opacities)
        {
            for (var i = 0; i < samples.Length; i++)
            {
                var index = Sample(pixels, i, _image.Bits);
                samples[i] = index < opacities.Length ? opacities[index] : (byte)255;
            }

            return;
        }

        var pixel = _image.BytesPerPixel;
        var opacity = _image.Bits / 8;
        var (from, count) = _opacity ? (pixel - opacity, opacity) : (0, pixel - opacity);

        // Only pixels with an opacity of their own are taken apart: their samples are of 8 or 16 bits.
        if (_image.Channels is not (2 or 4))
        {
            pixels.CopyTo(samples);
            return;
        }

        for (var at = 0; at < samples.Length; at += count, from += pixel)
        {
            for (var i = 0; i < count; i++)
            {
                samples[at + i] = pixels[from + i];
            }
        }
    }

    /// <summary>Gives the next row of the image as the file packs it, put together from its passes where there are several.</summary>
    private ReadOnlySpan<byte> Pixels()
    {
        if (!_image.Interlaced)
        {
            return _passes[0].Next();
        }

        var row = _pixels.AsSpan(0, (int)_image.Row);
        row.Clear();

        for (var i = 0; i < _passes.Length; i++)
        {
            var pass = _image.Passes[i];

            if (_row >= pass.Y && (_row - pass.Y) % pass.DownStep == 0)
            {
                Spread(_passes[i].Next(), pass, row);
            }
        }

        return row;
    }

    /// <summary>Puts each pixel of a pass's row at its column of the image's.</summary>
    private void Spread(ReadOnlySpan<byte> from, PngPass pass, Span<byte> row)
    {
        var bits = _image.Bits * _image.Channels;

        if (bits < 8)
        {
            for (var column = 0; column < pass.Columns; column++)
            {
                var bit = (pass.X + ((long)column * pass.AcrossStep)) * bits;
                row[(int)(bit / 8)] |= (byte)(Sample(from, column, bits) << (8 - bits - (int)(bit % 8)));
            }

            return;
        }

        var pixel = bits / 8;

        for (var column = 0; column < pass.Columns; column++)
        {
            from.Slice(column * pixel, pixel).CopyTo(row[(int)((pass.X + ((long)column * pass.AcrossStep)) * pixel)..]);
        }
    }

    /// <summary>Reads sample <paramref name="index"/> of a row of samples of <paramref name="bits"/> bits, 8 at most, packed from the high bit.</summary>
    private static int Sample(ReadOnlySpan<byte> row, int index, int bits)
    {
        var bit = (long)index * bits;
        return (row[(int)(bit / 8)] >> (8 - bits - (int)(bit % 8))) & ((1 << bits) - 1);
    }
}
