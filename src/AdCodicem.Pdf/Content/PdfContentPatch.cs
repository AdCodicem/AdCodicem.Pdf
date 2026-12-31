namespace AdCodicem.Pdf.Content;

/// <summary>
/// What an edit made of some content, without the content: runs of the original, as places in it, and what is written between them. A page's content is read again
/// as it is saved, so that no more than one page's is held.
/// </summary>
internal sealed class PdfContentPatch
{
    /// <summary>The size of a run.</summary>
    private const int RunSize = 12;

    private readonly Run[] _runs;
    private readonly byte[] _own;
    private readonly int _originalLength;

    /// <summary>How much of the start and of the end is left out.</summary>
    private readonly (int Start, int End) _leftOut;

    /// <summary>Initializes a patch from its runs, none of them empty.</summary>
    public PdfContentPatch(Run[] runs, byte[] own, int originalLength)
        : this(runs, own, originalLength, default)
    {
    }

    private PdfContentPatch(Run[] runs, byte[] own, int originalLength, (int Start, int End) leftOut) =>
        (_runs, _own, _originalLength, _leftOut) = (runs, own, originalLength, leftOut);

    /// <summary>A run.</summary>
    /// <param name="Start">Where it starts in the original, or in what is written.</param>
    /// <param name="End">Where it ends.</param>
    /// <param name="IsOwn">Whether it is written rather than kept.</param>
    internal readonly record struct Run(int Start, int End, bool IsOwn);

    /// <summary>Gets how many bytes it takes.</summary>
    public long Size => (_runs.Length * (long)RunSize) + _own.Length;

    /// <summary>
    /// Gives the patch that makes the same but for the first <paramref name="start"/> bytes and the last <paramref name="end"/>, which must be the original's; null where the
    /// edit changed something there.
    /// </summary>
    public PdfContentPatch? Without(int start, int end)
    {
        var (sameStart, sameEnd) = Same();
        return start <= sameStart && end <= sameEnd ? new PdfContentPatch(_runs, _own, _originalLength, (start, end)) : null;
    }

    /// <summary>Makes the content of <paramref name="original"/>, a line between two runs that did not follow each other.</summary>
    /// <exception cref="InvalidDataException"><paramref name="original"/> is not as long as what was edited.</exception>
    public ReadOnlyMemory<byte> Apply(ReadOnlySpan<byte> original)
    {
        if (original.Length != _originalLength)
        {
            throw new InvalidDataException("The content of a page is not what it was when it was edited: the file changed since.");
        }

        var length = 0L;

        foreach (var run in _runs)
        {
            length += run.End - run.Start + 1;
        }

        var content = new byte[length];
        var written = 0;
        var last = default(Run);

        foreach (var run in _runs)
        {
            if (written > 0 && content[written - 1] != (byte)'\n' && !Follows(run, last))
            {
                content[written++] = (byte)'\n';
            }

            (run.IsOwn ? _own : original)[run.Start..run.End].CopyTo(content.AsSpan(written));
            written += run.End - run.Start;
            last = run;
        }

        return content.AsMemory(0, written)[_leftOut.Start..^_leftOut.End];
    }

    private static bool Follows(Run run, Run last) => run.IsOwn == last.IsOwn && run.Start == last.End;

    /// <summary>Gives how many bytes at the start and at the end are those the original starts and ends with, however many runs they were kept in.</summary>
    private (int Start, int End) Same()
    {
        var first = 0;

        while (first < _runs.Length && !_runs[first].IsOwn && _runs[first].Start == (first == 0 ? 0 : _runs[first - 1].End))
        {
            first++;
        }

        var last = _runs.Length - 1;

        while (last >= 0 && !_runs[last].IsOwn && _runs[last].End == (last == _runs.Length - 1 ? _originalLength : _runs[last + 1].Start))
        {
            last--;
        }

        return (first == 0 ? 0 : _runs[first - 1].End, last == _runs.Length - 1 ? 0 : _originalLength - _runs[last + 1].Start);
    }
}
