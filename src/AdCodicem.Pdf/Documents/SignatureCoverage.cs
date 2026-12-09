using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Decides a signature's coverage (<see cref="PdfSignatureCoverage"/>) from its byte range, where its dictionary and its
/// <c>/Contents</c> lie, the file's length and its revisions' ends.
/// </summary>
/// <remarks>
/// Every value of the range is weighed against the file's length before it is used, and none sizes anything: the range is
/// read once, as long as the parser admitted it. The checks run from what makes the range meaningless to what places it:
/// a range that is absent or a placeholder, a dictionary with no bytes of its own, a <c>/Contents</c> of zeros; a range
/// that is not what the specification requires; a dictionary whose <c>/Contents</c> cannot be told apart, or that runs past
/// what the reader reads of one object; a gap that is not exactly that <c>/Contents</c>; then where the covered bytes end
/// against the revisions.
/// </remarks>
internal static class SignatureCoverage
{
    /// <summary>The longest line end a revision's end may hold past its <c>%%EOF</c>: CR LF.</summary>
    private const int LongestLineEnd = 2;

    /// <summary>Decides the coverage, and the revision the covered bytes end with when they end at one.</summary>
    /// <param name="form">What the <c>/ByteRange</c> is.</param>
    /// <param name="ranges">Its integers, when <paramref name="form"/> is <see cref="SignatureRangeForm.Integers"/>.</param>
    /// <param name="place">Where the dictionary is written.</param>
    /// <param name="bytes">What lexing the dictionary's own bytes found, when <paramref name="place"/> is <see cref="SignaturePlace.InFile"/>.</param>
    /// <param name="legacyUsageRights">Whether the signature is the usage rights of PDF 1.5, <c>/Perms /UR</c>.</param>
    /// <param name="source">The file, whose length bounds the range and whose bytes say where a line end lies.</param>
    /// <param name="revisions">Where each revision ends.</param>
    /// <param name="revision">The index of the revision the covered bytes end with, or null.</param>
    /// <param name="defect">Why the coverage is malformed or partial; <see cref="SignatureCoverageDefect.None"/> otherwise.</param>
    public static PdfSignatureCoverage Decide(
        SignatureRangeForm form,
        ReadOnlySpan<long> ranges,
        SignaturePlace place,
        in SignatureBytes bytes,
        bool legacyUsageRights,
        PdfFileSource source,
        RevisionBoundaries revisions,
        out int? revision,
        out SignatureCoverageDefect defect)
    {
        revision = null;
        defect = SignatureCoverageDefect.None;

        switch (form)
        {
            case SignatureRangeForm.Absent when legacyUsageRights:
                return PdfSignatureCoverage.NotApplicable;
            case SignatureRangeForm.HoldsName:
                return PdfSignatureCoverage.Placeholder;
            case SignatureRangeForm.Absent or SignatureRangeForm.Other:
                defect = SignatureCoverageDefect.RangeMalformed;
                return PdfSignatureCoverage.Malformed;
        }

        if (IsAllZero(ranges))
        {
            return PdfSignatureCoverage.Placeholder;
        }

        // A dictionary outside the file's own bytes has no bytes of its own a range could leave out.
        if (place != SignaturePlace.InFile)
        {
            defect = place == SignaturePlace.InObjectStream ? SignatureCoverageDefect.InObjectStream : SignatureCoverageDefect.WrittenApart;
            return PdfSignatureCoverage.Malformed;
        }

        // A /Contents of zeros is a placeholder whatever its range says: a tool that reserves room may write any range.
        if (bytes.Status == SignatureBytesStatus.Located && bytes.AllZero)
        {
            return PdfSignatureCoverage.Placeholder;
        }

        if (!IsWellFormed(ranges, source.Length))
        {
            defect = SignatureCoverageDefect.RangeMalformed;
            return PdfSignatureCoverage.Malformed;
        }

        switch (bytes.Status)
        {
            case SignatureBytesStatus.Cut:
                return PdfSignatureCoverage.Undecidable;
            case SignatureBytesStatus.Located when bytes.Digits > 0 && bytes.Digits % 2 == 0:
                break;
            default:
                defect = SignatureCoverageDefect.GapNotContents;
                return PdfSignatureCoverage.Malformed;
        }

        var (gaps, contentsGap) = CountGaps(ranges, bytes.Contents);

        if (!contentsGap)
        {
            defect = SignatureCoverageDefect.GapNotContents;
            return PdfSignatureCoverage.Malformed;
        }

        var covered = ranges[^2] + ranges[^1];

        // Bytes other than the signature's own /Contents left out: another gap, or the dictionary's end past the range's.
        if (gaps > 1 || bytes.Dictionary.End > covered)
        {
            defect = SignatureCoverageDefect.BytesLeftOut;
            return PdfSignatureCoverage.Partial;
        }

        var placed = Place(covered, source, revisions, out revision);
        defect = placed == PdfSignatureCoverage.Partial ? SignatureCoverageDefect.EndsInsideRevision : SignatureCoverageDefect.None;
        return placed;
    }

    /// <summary>
    /// Whether the range is two pairs or more of zeros, the placeholder pyHanko and others write before they sign; an empty
    /// range, or one of fewer integers, is no placeholder but malformed.
    /// </summary>
    private static bool IsAllZero(ReadOnlySpan<long> ranges)
    {
        if (ranges.Length < 4)
        {
            return false;
        }

        foreach (var value in ranges)
        {
            if (value != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether the range is pairs of non-negative integers, two pairs or more, starting at 0, ascending, not overlapping and
    /// inside a file of <paramref name="length"/> bytes. Each value is weighed against the length before it is added, so that
    /// no sum overflows.
    /// </summary>
    private static bool IsWellFormed(ReadOnlySpan<long> ranges, long length)
    {
        if (ranges.Length < 4 || ranges.Length % 2 != 0 || ranges[0] != 0)
        {
            return false;
        }

        long previousEnd = 0;

        for (var i = 0; i < ranges.Length; i += 2)
        {
            var offset = ranges[i];
            var count = ranges[i + 1];

            if (offset < previousEnd || offset > length || count < 0 || count > length - offset)
            {
                return false;
            }

            previousEnd = offset + count;
        }

        return true;
    }

    /// <summary>
    /// Counts the gaps a well-formed range leaves — runs of one byte or more between its pairs — and says whether one of them
    /// is exactly <paramref name="contents"/>.
    /// </summary>
    private static (int Gaps, bool ContentsGap) CountGaps(ReadOnlySpan<long> ranges, PdfFileRange contents)
    {
        var gaps = 0;
        var contentsGap = false;

        for (var i = 2; i < ranges.Length; i += 2)
        {
            var start = ranges[i - 2] + ranges[i - 1];
            var end = ranges[i];

            if (end > start)
            {
                gaps++;
                contentsGap |= start == contents.Offset && end == contents.End;
            }
        }

        return (gaps, contentsGap);
    }

    /// <summary>
    /// The revision a byte range of direct integers ends with, when it is well formed: the one <see cref="Decide"/> places it
    /// against, its gaps aside, always one whose end is known; null otherwise.
    /// </summary>
    internal static int? RevisionEnding(ReadOnlySpan<long> ranges, PdfFileSource source, RevisionBoundaries revisions)
    {
        if (!IsWellFormed(ranges, source.Length))
        {
            return null;
        }

        _ = Place(ranges[^2] + ranges[^1], source, revisions, out var revision);
        return revision;
    }

    /// <summary>Places the end of the covered bytes against the revisions' ends.</summary>
    private static PdfSignatureCoverage Place(long covered, PdfFileSource source, RevisionBoundaries revisions, out int? revision)
    {
        revision = null;
        var ends = revisions.Ends;

        if (!revisions.IsReliable || ends.Count == 0)
        {
            return PdfSignatureCoverage.Undecidable;
        }

        var unknown = false;

        for (var i = 0; i < ends.Count; i++)
        {
            var end = ends[i];

            if (end < 0)
            {
                unknown = true;
                continue;
            }

            if (EndsAt(covered, revisions.MarkerOf(i), end, source))
            {
                revision = i;
                return i == ends.Count - 1 && end == source.Length ? PdfSignatureCoverage.WholeFile : PdfSignatureCoverage.WholeRevision;
            }
        }

        return unknown ? PdfSignatureCoverage.Undecidable : PdfSignatureCoverage.Partial;
    }

    /// <summary>
    /// Whether covered bytes ending at <paramref name="covered"/> end at a revision ending at <paramref name="end"/>: anywhere
    /// from the end of its marker, <paramref name="marker"/>, to its end; where the marker's end is unknown, exactly there, or
    /// just before the line end that closes it — LF, CR or CR LF.
    /// </summary>
    private static bool EndsAt(long covered, long marker, long end, PdfFileSource source)
    {
        if (marker >= 0)
        {
            return covered >= marker && covered <= end;
        }

        if (covered == end)
        {
            return true;
        }

        // One unsigned comparison bounds the distance both ways before it becomes a window's length: covered bytes past the
        // end make it negative, which no cast to int may turn into a short window in a file past 4 GiB (#723).
        var distance = end - covered;

        if ((ulong)distance > LongestLineEnd)
        {
            return false;
        }

        using var window = source.GetWindow(covered, (int)distance);
        return window.Memory.Span switch
        {
            [(byte)'\n'] or [(byte)'\r'] or [(byte)'\r', (byte)'\n'] => true,
            _ => false,
        };
    }
}

/// <summary>Where a signature dictionary is written.</summary>
internal enum SignaturePlace : byte
{
    /// <summary>
    /// In the file's own bytes: an indirect object of its own, or written direct in one — a field's <c>/V</c>, an entry of
    /// <c>/Perms</c> — that keys lead to.
    /// </summary>
    InFile,

    /// <summary>Written direct where no key leads to it from an object of the file's own: no bytes of its own to lex.</summary>
    Direct,

    /// <summary>In an object stream, compressed with others.</summary>
    InObjectStream,
}
