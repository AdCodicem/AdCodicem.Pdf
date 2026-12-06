using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A source that gives at most a set number of bytes a read, whatever it is asked for, as a caller's source over a store
/// of blocks may. <see cref="PdfFileSource.Read"/> returns the count read, and the reader asks again for the rest (#52):
/// with <paramref name="servesRest"/> the source gives it; without, the read that asks for the rest of one the cap cut
/// gives none, which ends the data there for that read, so that the reader takes the bytes it was given as all the file
/// holds there.
/// </summary>
/// <remarks>
/// Without <paramref name="servesRest"/>, the data ends where each cut read ends and goes on for the next read, which
/// <see cref="PdfFileSource.Read"/>'s contract does not allow: it stands for a source whose end moves, and holds the
/// reader's bounds and decisions there, as the tests written before #52 do.
/// </remarks>
/// <param name="data">The file.</param>
/// <param name="cap">The most bytes a read gives.</param>
/// <param name="servesRest">Whether the read that asks for the rest of one the cap cut gives it.</param>
internal sealed class CappedReadSource(byte[] data, int cap, bool servesRest = false) : PdfFileSource
{
    private bool _cut;

    /// <inheritdoc/>
    public override long Length => data.Length;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        if (_cut)
        {
            _cut = false;
            return 0;
        }

        if (offset < 0 || offset >= data.Length)
        {
            return 0;
        }

        var held = (int)Math.Min(buffer.Length, data.Length - offset);
        var count = Math.Min(held, cap);
        _cut = !servesRest && count < held;
        data.AsSpan((int)offset, count).CopyTo(buffer);
        return count;
    }
}
