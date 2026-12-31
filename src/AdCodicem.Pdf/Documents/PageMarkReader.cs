using System.Buffers;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Finds the marks the library put on pages, by what their streams say (<see cref="PageMarks"/>).</summary>
/// <remarks>
/// A file may say anything there. A page is taken for ours only where its streams are as the library leaves them: our prefix first, our suffix last,
/// between them the streams the record says the page had, and each mark a part of its own of one of the two, which draws and leaves nothing open, and
/// nothing else but what closes and moves the page's content.
/// Any other is left as it is, its marks someone else's, or ours damaged.
/// </remarks>
/// <param name="reader">What loads the streams.</param>
/// <param name="weigh">Is told what reading a page takes, past what the file holds for it: a file may have many pages name the same streams.</param>
internal sealed class PageMarkReader(PdfFileReader reader, Action<long> weigh)
{
    /// <summary>What a stream a list names, or a mark, weighs.</summary>
    private const long EntryCost = 16;

    /// <summary>What the library writes in its streams beside the marks: <c>q</c>, <c>Q</c>, <c>ET</c>, <c>EMC</c>, <c>cm</c>, <c>re W n</c> and numbers. Nothing is drawn with it alone.</summary>
    private static readonly SearchValues<byte> Around = SearchValues.Create("qQETMCcmreWn0123456789.- \n"u8);

    private readonly PdfFileReader _reader = reader;
    private readonly Action<long> _weigh = weigh;
    private readonly HashSet<PdfContentSequence.StreamPlace> _read = [];

    /// <summary>Whether the object of each number a page's <c>/Contents</c> named says it is ours.</summary>
    private readonly Dictionary<int, bool> _marked = new(SeededComparer.Instance);

    /// <summary>The objects a page's <c>/Contents</c> named that are one stream, none of ours: none is loaded again to know.</summary>
    private readonly HashSet<int> _plain = new(SeededComparer.Instance);

    /// <summary>What a page has of ours.</summary>
    internal closed record Found;

    /// <summary>Nothing.</summary>
    internal sealed record Nothing : Found;

    /// <summary>A stream that says it is ours, on a page that is not as the library leaves one.</summary>
    internal sealed record Foreign : Found;

    /// <summary>What the library left.</summary>
    /// <param name="Marks">What the page's record says.</param>
    /// <param name="Prefix">The prefix, decoded.</param>
    /// <param name="Suffix">The suffix, decoded.</param>
    internal sealed record Ours(PageMarks Marks, ReadOnlyMemory<byte> Prefix, ReadOnlyMemory<byte> Suffix) : Found
    {
        /// <summary>Gives what draws a mark of the page.</summary>
        public ReadOnlyMemory<byte> ContentOf(PageMarks.Mark mark) => (mark.Place.IsInPrefix ? Prefix : Suffix).Slice(mark.Place.Start, mark.Place.Length);

        /// <summary>Gives what is left, and the page's content then, in streams no object is yet, once the marks known as <paramref name="gone"/> says are taken out; null where it has none of them.</summary>
        /// <param name="pieces">The page's content.</param>
        /// <param name="gone">What they are known by.</param>
        public (Ours Left, PdfArray Contents)? Without(PdfArray pieces, HashSet<PdfMarkId> gone)
        {
            if (Array.TrueForAll(Marks.Marks, IsKept))
            {
                return null;
            }

            var moved = new PageMarks.Section[Marks.Marks.Length];
            var (prefix, suffix) = (Joined(isInPrefix: true), Joined(isInPrefix: false));
            var left = new Ours(
                Marks with { Marks = [.. Marks.Marks.Select((mark, at) => mark with { Place = moved[at] }).Where(IsKept)] }, prefix, suffix);
            var contents = new PdfArray(pieces.Count);

            for (var i = 0; i < pieces.Count; i++)
            {
                contents.Add(i == pieces.Count - 1 ? Stream(left.Marks.ToRecord(), suffix) : i == 0 ? Stream(PageMarks.OfPrefix(), prefix) : pieces[i]);
            }

            return (left, contents);

            bool IsKept(PageMarks.Mark mark) => mark.Id is not { } id || !gone.Contains(id);

            ReadOnlyMemory<byte> Joined(bool isInPrefix)
            {
                var joined = new ArrayBufferWriter<byte>();
                var from = isInPrefix ? Prefix : Suffix;
                var (end, taken) = (0, 0);

                // In the order they are drawn, one that draws nothing before the one that starts there.
                foreach (var at in Enumerable.Range(0, moved.Length).Where(at => Marks.Marks[at].Place.IsInPrefix == isInPrefix)
                    .OrderBy(at => Marks.Marks[at].Place.Start).ThenBy(at => Marks.Marks[at].Place.Length))
                {
                    var mark = Marks.Marks[at];
                    moved[at] = mark.Place with { Start = mark.Place.Start - taken };

                    if (!IsKept(mark))
                    {
                        joined.Write(from.Span[end..mark.Place.Start]);
                        end = mark.Place.Start + mark.Place.Length;
                        taken += mark.Place.Length;
                    }
                }

                joined.Write(from.Span[end..]);
                return joined.WrittenMemory;
            }
        }

        private static PdfStream Stream(PdfDictionary record, ReadOnlyMemory<byte> data)
        {
            var dictionary = new PdfDictionary(2);
            dictionary.Set(PageMarks.Key, record);
            return new PdfStream(dictionary, PdfStreamData.FromMemory(data));
        }
    }

    /// <summary>Reads what <paramref name="contents"/>, the value of a page's <c>/Contents</c>, has of ours.</summary>
    /// <exception cref="PdfLimitExceededException">A limit was reached: the pages name the same streams again and again.</exception>
    public Found Of(PdfObject? contents)
    {
        var number = contents is PdfReference reference ? reference.Id.Number : 0;

        if (contents is null || _plain.Contains(number))
        {
            return new Nothing();
        }

        var value = contents.Resolve();

        if (value is not PdfArray pieces)
        {
            if (value is PdfStream stream && stream.Dictionary.ContainsKey(PageMarks.Key))
            {
                return Read(new PdfArray([contents])) is { } alone ? alone : new Foreign();
            }

            if (number != 0)
            {
                _ = _plain.Add(number);
            }

            return new Nothing();
        }

        _weigh(pieces.Count * EntryCost);
        var isMarked = false;

        foreach (var piece in pieces)
        {
            isMarked |= IsMarked(piece);
        }

        return !isMarked ? new Nothing() : Read(pieces) is { } ours ? ours : new Foreign();
    }

    private bool IsMarked(PdfObject piece)
    {
        var number = piece is PdfReference reference ? reference.Id.Number : 0;

        if (!_marked.TryGetValue(number, out var isMarked))
        {
            isMarked = piece.Resolve() is PdfStream stream && stream.Dictionary.ContainsKey(PageMarks.Key);

            if (number != 0)
            {
                _marked.Add(number, isMarked);
            }
        }

        return isMarked;
    }

    private Ours? Read(PdfArray pieces)
    {
        if (pieces[^1].Resolve() is not PdfStream suffix || suffix.Dictionary.GetDictionary(PageMarks.Key) is not { } record)
        {
            return null;
        }

        // The record is read again for each page that names the stream.
        _weigh(PageResources.WeightOf(record));

        if (PageMarks.Read(record) is not { } marks)
        {
            return null;
        }

        var prefix = ReadOnlyMemory<byte>.Empty;

        if (pieces.Count > 1)
        {
            if (pieces.Count == 2 || pieces[0].Resolve() is not PdfStream first || !PageMarks.IsPrefix(first) || !Decode(first, out prefix))
            {
                return null;
            }
        }

        return Holds(marks.Contents, pieces) && Decode(suffix, out var last) && AreApart(marks, prefix, last) ? new Ours(marks, prefix, last) : null;
    }

    /// <summary>Whether the streams <paramref name="contents"/> gives are those between the first of <paramref name="pieces"/> and the last.</summary>
    private static bool Holds(PdfObject? contents, PdfArray pieces)
    {
        var between = Math.Max(0, pieces.Count - 2);

        switch (contents?.Resolve())
        {
            case PdfArray recorded:
                if (recorded.Count != between)
                {
                    return false;
                }

                for (var i = 0; i < between; i++)
                {
                    if (!AreSame(recorded[i], pieces[i + 1]))
                    {
                        return false;
                    }
                }

                return true;
            case PdfStream:
                return between == 1 && AreSame(contents, pieces[1]);
            default:
                return between == 0;
        }
    }

    private static bool AreSame(PdfObject left, PdfObject right) =>
        left is PdfReference one && right is PdfReference other ? one.Id == other.Id : PdfObjectComparer.Compare(left, right) == PdfObjectComparison.Identical;

    private bool Decode(PdfStream stream, out ReadOnlyMemory<byte> content)
    {
        content = PdfContentSequence.JoinAndMeasure(stream, _reader.Guard, _reader, new PdfDiagnostics(), _read, out var extent, out var weight);
        _weigh(Math.Max(0, weight));
        return extent == PdfContentExtent.Whole;
    }

    /// <summary>Whether each mark has a part of its own of its stream, which stands alone, and the streams have nothing else but what the library puts there.</summary>
    private static bool AreApart(PageMarks marks, ReadOnlyMemory<byte> prefix, ReadOnlyMemory<byte> suffix)
    {
        var sections = Array.ConvertAll(marks.Marks, static mark => mark.Place);

        // One that draws nothing on the page, as a title does where there is none, starts where the next does.
        Array.Sort(sections, static (left, right) => (left.Start, left.Length).CompareTo((right.Start, right.Length)));

        // The page's content is moved and cut in the prefix, as the record says, and nowhere else.
        return AreIn(prefix.Span, isPrefix: true, !prefix.IsEmpty && marks.Transform.Matrix != PageMatrix.Identity ? 1 : 0, !prefix.IsEmpty && marks.Transform.Clip is not null ? 1 : 0)
            && AreIn(suffix.Span, isPrefix: false, moves: 0, cuts: 0);

        bool AreIn(ReadOnlySpan<byte> content, bool isPrefix, int moves, int cuts)
        {
            var end = 0;

            foreach (var (isInPrefix, start, length) in sections)
            {
                if (isInPrefix != isPrefix)
                {
                    continue;
                }

                if (start < end || length > content.Length - start || !IsAround(content[end..start]))
                {
                    return false;
                }

                end = start + length;
                var balance = PdfContentBalance.Of((isPrefix ? prefix : suffix).Slice(start, length), new PdfDiagnostics());

                if (!balance.StandsAlone || balance.EndsInToken)
                {
                    return false;
                }
            }

            return IsAround(content[end..]) && moves == 0 && cuts == 0;

            bool IsAround(ReadOnlySpan<byte> between)
            {
                moves -= between.Count("cm"u8);
                cuts -= between.Count("re"u8);
                return !between.ContainsAnyExcept(Around);
            }
        }
    }
}
