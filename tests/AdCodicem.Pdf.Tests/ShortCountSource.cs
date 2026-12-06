using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A source whose reads give fewer bytes than asked where a test says, before the end of the file as well as at it, as a
/// caller's source may. <see cref="PdfFileSource.Read"/> returns the count read, and the reader asks again for the rest
/// (#52): with <paramref name="servesRest"/> the source gives it, as <paramref name="give"/> says; without, the read that
/// asks for the rest of a short one gives none, which ends the data there for that read, so that the reader takes the
/// bytes it was given as all the file holds there.
/// </summary>
/// <remarks>
/// Without <paramref name="servesRest"/>, the data ends where each short read ends and goes on for the next read, which
/// <see cref="PdfFileSource.Read"/>'s contract does not allow: it stands for a source whose end moves, and holds the
/// reader's bounds and decisions there, as the tests written before #52 do.
/// </remarks>
/// <param name="data">The file.</param>
/// <param name="give">
/// How many bytes a read gives, from where it starts in the file and how many of those it asked for the file holds; a
/// count outside zero to that many is taken as the nearer bound.
/// </param>
/// <param name="servesRest">Whether the read that asks for the rest of a short one is served as any other read is.</param>
internal sealed class ShortCountSource(byte[] data, Func<long, int, int> give, bool servesRest = false) : PdfFileSource
{
    private bool _short;

    /// <summary>
    /// Gets how many reads gave fewer bytes than the file holds of what they asked for, the reads that ask for the rest of
    /// a short one and get none left out.
    /// </summary>
    public int ShortReads { get; private set; }

    /// <inheritdoc/>
    public override long Length => data.Length;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        if (_short)
        {
            _short = false;
            return 0;
        }

        if (offset < 0 || offset >= data.Length)
        {
            return 0;
        }

        var held = (int)Math.Min(buffer.Length, data.Length - offset);
        var count = Math.Clamp(give(offset, held), 0, held);
        ShortReads += count < held ? 1 : 0;
        _short = !servesRest && count > 0 && count < held;
        data.AsSpan((int)offset, count).CopyTo(buffer);
        return count;
    }
}
