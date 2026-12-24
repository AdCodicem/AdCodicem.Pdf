using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>Reads the pieces of an image file one after another, forward, as the one stream they make.</summary>
/// <remarks>
/// A read is filled as long as the pieces go on: what decodes them is asked for the same bytes at the same calls, however the
/// caller's stream splits its own.
/// </remarks>
/// <param name="file">The image file, which this stream does not own.</param>
/// <param name="pieces">The pieces, each in the file.</param>
internal sealed class ImagePieceStream(PdfFileSource file, ImagePieces pieces) : ForwardStream
{
    private int _piece;
    private long _into;

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        var total = 0;

        while (_piece < pieces.Count && total < buffer.Length)
        {
            var (offset, length, written) = pieces[_piece];

            if (_into == length)
            {
                _piece++;
                _into = 0;
                continue;
            }

            var part = buffer.Slice(total, (int)Math.Min(buffer.Length - total, length - _into));
            var read = part.Length;

            if (written is not null)
            {
                written.AsSpan((int)_into, read).CopyTo(part);
            }
            else
            {
                read = file.Read(offset + _into, part);
            }

            if (read == 0)
            {
                throw new EndOfStreamException("The image file ends before the data read from it when it was opened: it was cut since.");
            }

            _into += read;
            total += read;
        }

        return total;
    }
}
