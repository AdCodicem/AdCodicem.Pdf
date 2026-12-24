using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The data of one stream made of an image file, as the stretches of the file it lies in, one after another, and the few bytes
/// written in place of the file's: nothing of the data itself is held.
/// </summary>
/// <param name="budget">What the pieces of the whole image file are counted against.</param>
/// <param name="paid">How many of the first pieces were counted already.</param>
internal sealed class ImagePieces(ImagePieceBudget budget, int paid = 0)
{
    private readonly List<(long Offset, long Length)> _pieces = [];
    private readonly List<byte[]> _written = [];

    /// <summary>Gets how many bytes the pieces hold in all.</summary>
    public long Length { get; private set; }

    /// <summary>Gets how many pieces there are.</summary>
    public int Count => _pieces.Count;

    /// <summary>
    /// Gives piece <paramref name="index"/>: where it lies in the file and how long it is, or the bytes that stand in its place.
    /// </summary>
    public (long Offset, long Length, byte[]? Written) this[int index]
    {
        get
        {
            var (offset, length) = _pieces[index];
            return offset < 0 ? (0, length, _written[(int)~offset]) : (offset, length, null);
        }
    }

    /// <summary>Adds the <paramref name="length"/> bytes of the file at <paramref name="offset"/>, joined to the piece before where they follow it.</summary>
    /// <exception cref="PdfLimitExceededException">The pieces of the file pass the guard.</exception>
    public void Add(long offset, long length)
    {
        if (length <= 0)
        {
            return;
        }

        if (_pieces is [.., { Offset: >= 0 } last] && last.Offset + last.Length == offset)
        {
            _pieces[^1] = (last.Offset, last.Length + length);
            Length += length;
            return;
        }

        Append(offset, length);
    }

    /// <summary>Adds bytes the file does not hold.</summary>
    /// <exception cref="PdfLimitExceededException">The pieces of the file pass the guard.</exception>
    public void Write(byte[] bytes)
    {
        _written.Add(bytes);
        Append(~(long)(_written.Count - 1), bytes.Length);
    }

    private void Append(long offset, long length)
    {
        if (_pieces.Count >= paid)
        {
            budget.Take(1);
        }

        _pieces.Add((offset, length));
        Length += length;
    }
}
