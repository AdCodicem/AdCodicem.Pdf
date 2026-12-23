using System.Buffers;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The rows of one pass of a PNG image, inflated and their filters undone one at a time: two rows are held. Data that ends or
/// is damaged before the pass does gives rows of zeros from there on.
/// </summary>
internal sealed class PngRows : IDisposable
{
    private readonly PngInflater _inflater;
    private readonly int _length;
    private readonly int _pixel;
    private byte[] _row;
    private byte[] _above;
    private long _skip;

    /// <summary>Opens the rows of <paramref name="pass"/>, one of <paramref name="image"/>'s, over the image file.</summary>
    public PngRows(PdfFileSource file, PngImage image, PngPass pass)
    {
        _inflater = new PngInflater(file, image.Data);
        _length = checked((int)(pass.RowLength + 1));
        _pixel = image.BytesPerPixel;
        _skip = pass.Start;
        _row = ArrayPool<byte>.Shared.Rent(_length);
        _above = ArrayPool<byte>.Shared.Rent(_length);
        _row.AsSpan(0, _length).Clear();
        _above.AsSpan(0, _length).Clear();
    }

    /// <summary>Gives the next row, its samples packed as the file packs them: good until the next is asked for.</summary>
    /// <exception cref="IOException">The image file cannot be read.</exception>
    public ReadOnlySpan<byte> Next()
    {
        (_row, _above) = (_above, _row);
        var row = _row.AsSpan(0, _length);

        while (_skip > 0 && _inflater.Skip(_skip) is > 0 and var skipped)
        {
            _skip -= skipped;
        }

        var held = 0;

        while (held < _length && _inflater.Read(row[held..]) is > 0 and var read)
        {
            held += read;
        }

        row[held..].Clear();

        // A row the data does not hold at all is blank, not a copy of the one above. One of an unknown filter is left as it is.
        if (held > 0)
        {
            _ = PredictorTransform.UndoPngRow(row[0], row[1..], _above.AsSpan(1, _length - 1), _pixel);
        }

        return row[1..];
    }

    /// <summary>
    /// Counts what the data of <paramref name="image"/> decodes to, and tells whether it holds every row: what the rows given do
    /// not say.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static bool AreWhole(PdfFileSource file, PngImage image, CancellationToken cancellationToken)
    {
        using var inflater = new PngInflater(file, image.Data);
        var left = image.DecodedLength;

        while (left > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (inflater.Skip(left) is not (> 0 and var skipped))
            {
                return false;
            }

            left -= skipped;
        }

        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_row.Length > 0)
        {
            _inflater.Dispose();
            ArrayPool<byte>.Shared.Return(_row);
            ArrayPool<byte>.Shared.Return(_above);
            (_row, _above) = ([], []);
        }
    }
}
