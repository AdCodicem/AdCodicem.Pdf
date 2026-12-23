using System.Buffers;
using System.IO.Compression;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The rows of one pass of a PNG image, inflated and their filters undone one at a time: two rows are held. Data that ends or
/// is damaged before the pass does gives rows of zeros from there on.
/// </summary>
internal sealed class PngRows : IDisposable
{
    private readonly ZLibStream _inflater;
    private readonly int _length;
    private readonly int _pixel;
    private byte[] _row;
    private byte[] _above;
    private long _skip;
    private bool _ended;

    /// <summary>Opens the rows of <paramref name="pass"/>, one of <paramref name="image"/>'s, over the image file.</summary>
    public PngRows(PdfFileSource file, PngImage image, PngPass pass)
    {
        _inflater = new ZLibStream(new ImagePieceStream(file, image.Data), CompressionMode.Decompress);
        _length = checked((int)pass.RowLength) + 1;
        _pixel = image.BytesPerPixel;
        _skip = pass.Start;
        _row = ArrayPool<byte>.Shared.Rent(_length);
        _above = ArrayPool<byte>.Shared.Rent(_length);
        _row.AsSpan(0, _length).Clear();
    }

    /// <summary>Gives the next row, its samples packed as the file packs them: good until the next is asked for.</summary>
    /// <exception cref="IOException">The image file cannot be read.</exception>
    public ReadOnlySpan<byte> Next()
    {
        (_row, _above) = (_above, _row);
        var row = _row.AsSpan(0, _length);

        // What comes before the pass is inflated into the row that follows it, and written over.
        while (_skip > 0 && !_ended)
        {
            _skip -= Inflate(row[..(int)Math.Min(_length, _skip)]);
        }

        var held = 0;

        while (held < _length && !_ended)
        {
            held += Inflate(row[held..]);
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
        using var inflater = new ZLibStream(new ImagePieceStream(file, image.Data), CompressionMode.Decompress);
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);

        try
        {
            var left = image.DecodedLength;

            while (left > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = inflater.Read(buffer, 0, (int)Math.Min(buffer.Length, left));

                if (read == 0)
                {
                    return false;
                }

                left -= read;
            }

            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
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

    private int Inflate(Span<byte> into)
    {
        try
        {
            var read = _inflater.Read(into);
            _ended = read == 0;
            return read;
        }
        catch (InvalidDataException)
        {
            _ended = true;
            return 0;
        }
    }
}
