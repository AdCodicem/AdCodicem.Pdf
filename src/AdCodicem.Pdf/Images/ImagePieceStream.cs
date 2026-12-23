using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>Reads the pieces of an image file one after another, forward, as the one stream they make.</summary>
/// <param name="file">The image file, which this stream does not own.</param>
/// <param name="pieces">The pieces, each in the file.</param>
internal sealed class ImagePieceStream(PdfFileSource file, ImagePieces pieces) : ForwardStream
{
    private int _piece;
    private long _into;

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        while (_piece < pieces.Count && !buffer.IsEmpty)
        {
            var (offset, length, _) = pieces[_piece];

            if (_into < length)
            {
                var read = file.Read(offset + _into, buffer[..(int)Math.Min(buffer.Length, length - _into)]);
                _into += read;
                return read;
            }

            _piece++;
            _into = 0;
        }

        return 0;
    }
}
