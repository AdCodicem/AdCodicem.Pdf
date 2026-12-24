using System.Buffers;
using System.Runtime.Intrinsics;

namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// Predicts the samples written to it before a compressor takes them: each row as PNG's Paeth filter does, the byte that names
/// it first, which <c>FlateDecode</c> undoes with a <c>/Predictor</c> of 15. Two rows are held, and what is predicted.
/// </summary>
/// <remarks>
/// One filter for every row, where PNG's encoders try the five of them on each: Paeth takes the nearest of the left, the upper
/// and the upper-left bytes, which is close to the best on a photograph and costs one pass.
/// </remarks>
internal sealed class PngPredictorStream : Stream
{
    /// <summary>How much is handed to the compressor at once, where rows are shorter: a call to it costs more than a short row.</summary>
    private const int BlockLength = 16 * 1024;

    private readonly Stream _compressor;
    private readonly int _pixel;
    private readonly int _length;
    private byte[] _row;
    private byte[] _above;
    private byte[] _predicted;
    private int _pending;
    private int _held;

    /// <summary>Initializes the stream over <paramref name="compressor"/>, which it disposes of.</summary>
    public PngPredictorStream(Stream compressor, SampleRows rows)
    {
        _compressor = compressor;
        _pixel = Math.Max(1, checked(rows.Colors * rows.BitsPerComponent) / 8);
        _length = checked((int)rows.Length);
        _row = ArrayPool<byte>.Shared.Rent(_length);
        _above = ArrayPool<byte>.Shared.Rent(_length);
        _predicted = ArrayPool<byte>.Shared.Rent(Math.Max(_length + 1, BlockLength));
        _above.AsSpan(0, _length).Clear();
    }

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException("The samples of an image being written have no length yet.");

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException("The samples of an image being written are written forward only.");
        set => throw new NotSupportedException("The samples of an image being written are written forward only.");
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            var count = Math.Min(buffer.Length, _length - _held);
            buffer[..count].CopyTo(_row.AsSpan(_held));
            _held += count;
            buffer = buffer[count..];

            if (_held == _length)
            {
                if (_pending > _predicted.Length - _length - 1)
                {
                    HandOver();
                }

                Predict();
                _pending += _length + 1;
                (_row, _above) = (_above, _row);
                _held = 0;
            }
        }
    }

    /// <inheritdoc/>
    public override void Flush()
    {
        // Rows go to the compressor whole, and the compressor's end is its writer's to say.
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The samples of an image being written do not read.");

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("The samples of an image being written are written forward only.");

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException("The samples of an image being written are written forward only.");

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && _row.Length > 0)
        {
            try
            {
                HandOver();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(_row);
                ArrayPool<byte>.Shared.Return(_above);
                ArrayPool<byte>.Shared.Return(_predicted);
                (_row, _above, _predicted) = ([], [], []);
                _compressor.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void HandOver()
    {
        _compressor.Write(_predicted, 0, _pending);
        _pending = 0;
    }

    private void Predict()
    {
        var row = _row.AsSpan(0, _length);
        var above = _above.AsSpan(0, row.Length);
        var predicted = _predicted.AsSpan(_pending + 1, row.Length);
        _predicted[_pending] = 4;

        for (var i = 0; i < Math.Min(_pixel, row.Length); i++)
        {
            predicted[i] = (byte)(row[i] - above[i]);
        }

        var at = _pixel;

        // Sixteen bytes at a time, their distances in twice the width; the last few one by one.
        for (; Vector128.IsHardwareAccelerated && at <= row.Length - Vector128<byte>.Count; at += Vector128<byte>.Count)
        {
            var left = Vector128.Create(row[(at - _pixel)..]);
            var up = Vector128.Create(above[at..]);
            var upLeft = Vector128.Create(above[(at - _pixel)..]);
            var nearest = Vector128.Narrow(
                PredictorTransform.Paeth(Vector128.WidenLower(left).AsInt16(), Vector128.WidenLower(up).AsInt16(), Vector128.WidenLower(upLeft).AsInt16()).AsUInt16(),
                PredictorTransform.Paeth(Vector128.WidenUpper(left).AsInt16(), Vector128.WidenUpper(up).AsInt16(), Vector128.WidenUpper(upLeft).AsInt16()).AsUInt16());
            (Vector128.Create(row[at..]) - nearest).CopyTo(predicted[at..]);
        }

        for (; at < row.Length; at++)
        {
            predicted[at] = (byte)(row[at] - PredictorTransform.Paeth(row[at - _pixel], above[at], above[at - _pixel]));
        }
    }
}
