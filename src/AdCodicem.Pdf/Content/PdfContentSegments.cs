using System.Buffers;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Content being edited: runs of the original, kept as places in it, and what is written between them. What was added last can be taken
/// back, and any run left out, before it is all written.
/// </summary>
/// <param name="originalLength">How long the original is.</param>
internal sealed class PdfContentSegments(int originalLength)
{
    private readonly List<PdfContentPatch.Run> _segments = [];
    private readonly ArrayBufferWriter<byte> _own = new();
    private bool _isApart;

    /// <summary>Starts the next run apart, though it may go on where the last ends, and gives its number.</summary>
    public int Part()
    {
        _isApart = true;
        return _segments.Count;
    }

    /// <summary>Keeps what the original has from <paramref name="start"/> to <paramref name="end"/>.</summary>
    public void Keep(int start, int end)
    {
        if (start == end)
        {
            return;
        }

        if (!_isApart && _segments.Count > 0 && _segments[^1] is { IsOwn: false } last && last.End == start)
        {
            _segments[^1] = last with { End = end };
        }
        else
        {
            _segments.Add(new PdfContentPatch.Run(start, end, IsOwn: false));
        }

        _isApart = false;
    }

    /// <summary>Writes <paramref name="content"/>, whole operations or part of one.</summary>
    public void Write(ReadOnlySpan<byte> content)
    {
        var start = _own.WrittenCount;
        _own.Write(content);

        if (!_isApart && _segments.Count > 0 && _segments[^1] is { IsOwn: true } last && last.End == start)
        {
            _segments[^1] = last with { End = _own.WrittenCount };
        }
        else
        {
            _segments.Add(new PdfContentPatch.Run(start, _own.WrittenCount, IsOwn: true));
        }

        _isApart = false;
    }

    /// <summary>Takes back the runs from number <paramref name="first"/> on.</summary>
    public void TakeBack(int first)
    {
        _segments.RemoveRange(first, _segments.Count - first);
        _isApart = true;
    }

    /// <summary>Leaves run number <paramref name="index"/> out.</summary>
    public void LeaveOut(int index) => _segments[index] = default;

    /// <summary>Gives what was made of the original, for later.</summary>
    public PdfContentPatch ToPatch() =>
        new([.. _segments.Where(static segment => segment.Start != segment.End)], _own.WrittenSpan.ToArray(), originalLength);
}
