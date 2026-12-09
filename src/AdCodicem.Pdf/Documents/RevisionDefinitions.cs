using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds where a revision placed an object: the entry the revision's own cross-reference sections give it, newest first,
/// then the sections of each revision before it — what the revision's view would read, without opening one (#713).
/// </summary>
/// <remarks>
/// One finder serves a listing: each section is read at most once, its rows kept while the listing lasts, so that a file
/// read for many signatures costs its sections once. A classic table is lexed in a window growing eightfold up to
/// <see cref="PdfReaderLimits.MaxXRefSectionLength"/>; a cross-reference stream is the object the reader's index places at
/// the section's offset, decoded under the reader's guards, its rows as long as its data. A section that cannot be read so
/// — a window the bound cuts, rows that break off, a stream a later revision rewrote — gives no row, and the search goes on
/// to the older ones: the opening chain has reported what is wrong with it. Nothing here is reported.
/// </remarks>
/// <param name="reader">The reader of the file.</param>
/// <param name="revisions">The revisions, with their sections.</param>
internal sealed class RevisionDefinitions(PdfFileReader reader, RevisionBoundaries revisions)
{
    private static readonly PdfName IndexKey = PdfName.Get("Index");

    /// <summary>The rows of each section read, by the section's offset; null for one that could not be read.</summary>
    private readonly Dictionary<long, Dictionary<int, XRefEntry>?> _rows = new(SeededComparer.Instance);

    /// <summary>
    /// Finds the entry revision <paramref name="revision"/> gives <paramref name="id"/>: the one of its newest section, or of
    /// an older revision's, that names its number. False when none does, when the newest that does frees it or gives it
    /// another generation, and when the revision's sections are not known.
    /// </summary>
    public bool TryFind(PdfObjectId id, int revision, out XRefEntry entry)
    {
        for (var i = revision; i >= 0; i--)
        {
            var sections = revisions.SectionsOf(i);

            for (var s = 0; s < sections.Count; s++)
            {
                var section = sections[s];

                if (!TryRowOf(section, id.Number, out entry))
                {
                    continue;
                }

                return entry.Kind == XRefEntryKind.Compressed
                    || (entry.Kind == XRefEntryKind.Regular && entry.Generation == id.Generation);
            }
        }

        entry = default;
        return false;
    }

    /// <summary>
    /// The row <paramref name="section"/> gives <paramref name="number"/>: a hybrid table's own row in use first, its
    /// stream's otherwise, which defines what the table hides from older readers.
    /// </summary>
    private bool TryRowOf(PdfXRefSection section, int number, out XRefEntry entry)
    {
        entry = default;

        switch (section.Kind)
        {
            case PdfXRefSectionKind.Table:
                return Rows(section.Offset, stream: false)?.TryGetValue(number, out entry) == true;
            case PdfXRefSectionKind.Stream:
                return Rows(section.Offset, stream: true)?.TryGetValue(number, out entry) == true;
            case PdfXRefSectionKind.HybridTable:
                var inTable = Rows(section.Offset, stream: false)?.TryGetValue(number, out entry) == true;

                if (inTable && entry.Kind != XRefEntryKind.Free)
                {
                    return true;
                }

                if (section.StreamOffset is { } at && Rows(at, stream: true) is { } hidden && hidden.TryGetValue(number, out var defined))
                {
                    entry = defined;
                    return true;
                }

                return inTable;
            default:
                return false;
        }
    }

    /// <summary>The rows of the section at <paramref name="at"/>, read once a listing.</summary>
    private Dictionary<int, XRefEntry>? Rows(long at, bool stream)
    {
        if (!_rows.TryGetValue(at, out var rows))
        {
            reader.Monitor.Check();
            rows = stream ? ReadStream(at) : ReadTable(at);
            _rows.Add(at, rows);
        }

        return rows;
    }

    /// <summary>The rows of the classic table whose <c>xref</c> keyword is at <paramref name="at"/>, or null.</summary>
    private Dictionary<int, XRefEntry>? ReadTable(long at)
    {
        if (at < 0 || at >= reader.Source.Length)
        {
            return null;
        }

        var bound = reader.Guard.Bound(PdfLimit.XRefSectionLength);
        var size = Math.Min(PdfFileReader.XRefWindow, bound);

        while (true)
        {
            using var window = reader.Source.GetWindow(at, size);
            var cut = window.Length == size && at + window.Length < reader.Source.Length;

            switch (ParseTable(window.Memory.Span, cut, reader.HeaderOffset, out var rows))
            {
                case TableRead.Whole:
                    return rows;
                case TableRead.Cut when size < bound:
                    size = (int)Math.Min((long)size * 8, bound);
                    continue;
                default:
                    return null;
            }
        }
    }

    /// <summary>What lexing a table in one window gave.</summary>
    internal enum TableRead
    {
        /// <summary>The table, up to its <c>trailer</c> keyword.</summary>
        Whole,

        /// <summary>The window's end cut the table.</summary>
        Cut,

        /// <summary>No table: no <c>xref</c> keyword, or rows that break off.</summary>
        Unreadable,
    }

    /// <summary>
    /// Lexes a classic table from its <c>xref</c> keyword to its <c>trailer</c>: each subsection's first number and count,
    /// then its rows, an offset, a generation and <c>n</c> or <c>f</c> each, however many bytes a row takes; the first row a
    /// number has is its own. Offsets are counted from the header, <paramref name="headerOffset"/> added.
    /// </summary>
    internal static TableRead ParseTable(ReadOnlySpan<byte> span, bool cut, long headerOffset, out Dictionary<int, XRefEntry>? rows)
    {
        rows = null;
        var lexer = new PdfLexer(span);

        if (!lexer.Read().IsKeyword("xref"u8))
        {
            return TableRead.Unreadable;
        }

        var read = new Dictionary<int, XRefEntry>(SeededComparer.Instance);

        while (true)
        {
            var first = lexer.Read();

            if (first.IsKeyword("trailer"u8))
            {
                rows = read;
                return TableRead.Whole;
            }

            var count = lexer.Read();

            if (first.Kind == PdfTokenKind.EndOfInput || count.Kind == PdfTokenKind.EndOfInput)
            {
                return cut ? TableRead.Cut : TableRead.Unreadable;
            }

            if (first.Kind != PdfTokenKind.Integer || count.Kind != PdfTokenKind.Integer
                || first.Integer < 0 || count.Integer < 0 || first.Integer + count.Integer > int.MaxValue)
            {
                return TableRead.Unreadable;
            }

            // The rows a count declares are lexed one by one, so that a count the window cannot hold ends at the window.
            for (var number = (int)first.Integer; number < first.Integer + count.Integer; number++)
            {
                var offset = lexer.Read();
                var generation = lexer.Read();
                var state = lexer.Read();

                if (state.Kind == PdfTokenKind.EndOfInput || (cut && state.End >= span.Length))
                {
                    return cut ? TableRead.Cut : TableRead.Unreadable;
                }

                if (offset.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer
                    || offset.Integer < 0 || generation.Integer is < 0 or > int.MaxValue)
                {
                    return TableRead.Unreadable;
                }

                var entry = state.IsKeyword("n"u8) && offset.Integer <= long.MaxValue - headerOffset
                    ? XRefEntry.Regular(offset.Integer + headerOffset, (int)generation.Integer)
                    : state.IsKeyword("f"u8) || state.IsKeyword("n"u8) ? XRefEntry.Free : (XRefEntry?)null;

                if (entry is not { } taken)
                {
                    return TableRead.Unreadable;
                }

                read.TryAdd(number, taken);
            }
        }
    }

    /// <summary>
    /// The rows of the cross-reference stream at <paramref name="at"/>: the object whose header is there, when the reader's
    /// index places it there, decoded; null otherwise.
    /// </summary>
    private Dictionary<int, XRefEntry>? ReadStream(long at)
    {
        if (at < 0 || at >= reader.Source.Length)
        {
            return null;
        }

        int number;
        int generation;

        using (var window = reader.Source.GetWindow(at, PdfFileReader.HeaderNumberReach))
        {
            var lexer = new PdfLexer(window.Memory.Span);
            var first = lexer.Read();
            var second = lexer.Read();

            if (first.Kind != PdfTokenKind.Integer || second.Kind != PdfTokenKind.Integer || !lexer.Read().IsKeyword("obj"u8)
                || first.Integer is < 1 or > int.MaxValue || second.Integer is < 0 or > ushort.MaxValue)
            {
                return null;
            }

            (number, generation) = ((int)first.Integer, (int)second.Integer);
        }

        if (!reader.Index.TryGet(number, out var placed) || placed.Kind != XRefEntryKind.Regular
            || placed.Offset + reader.HeaderOffset != at
            || reader.GetObject(new PdfObjectId(number, generation)) is not PdfStream stream)
        {
            return null;
        }

        return ParseStream(stream.Dictionary, PdfFilterPipeline.Decode(stream, null, reader.Guard).Span, reader.HeaderOffset);
    }

    /// <summary>
    /// The rows of a cross-reference stream whose dictionary is <paramref name="dictionary"/> and whose decoded data is
    /// <paramref name="data"/>: its <c>/W</c>, each width at most eight bytes, its <c>/Index</c> or <c>[0 /Size]</c>; the rows
    /// the data holds, the first a number has its own; null when the widths cannot be read.
    /// </summary>
    internal static Dictionary<int, XRefEntry>? ParseStream(PdfDictionary dictionary, ReadOnlySpan<byte> data, long headerOffset)
    {
        if (dictionary.GetArray(PdfName.W) is not { Count: >= 3 } w)
        {
            return null;
        }

        Span<int> widths = stackalloc int[3];

        for (var i = 0; i < 3; i++)
        {
            if (w.Resolved(i).AsInteger() is not { } width || width is < 0 or > 8)
            {
                return null;
            }

            widths[i] = (int)width;
        }

        var row = widths[0] + widths[1] + widths[2];

        if (row == 0)
        {
            return null;
        }

        var index = dictionary.GetArray(IndexKey);
        var size = dictionary.Get(PdfName.Size).AsInteger();
        var rows = new Dictionary<int, XRefEntry>(SeededComparer.Instance);
        var cursor = 0;
        var pairs = index is null ? 1 : index.Count / 2;

        for (var p = 0; p < pairs && cursor + row <= data.Length; p++)
        {
            var start = index is null ? 0 : index.Resolved(2 * p).AsInteger();
            var count = index is null ? size : index.Resolved((2 * p) + 1).AsInteger();

            if (start is not { } first || count is not { } rowsDeclared || first < 0 || rowsDeclared < 0 || first + rowsDeclared > int.MaxValue)
            {
                return rows;
            }

            for (var number = first; number < first + rowsDeclared && cursor + row <= data.Length; number++)
            {
                var type = widths[0] == 0 ? 1 : Field(data, ref cursor, widths[0]);
                var second = Field(data, ref cursor, widths[1]);
                var third = Field(data, ref cursor, widths[2]);
                var entry = type switch
                {
                    1 when second >= 0 && second <= long.MaxValue - headerOffset && third is >= 0 and <= int.MaxValue => XRefEntry.Regular(second + headerOffset, (int)third),
                    2 when second is >= 0 and <= int.MaxValue && third is >= 0 and <= int.MaxValue => XRefEntry.Compressed((int)second, (int)third),
                    _ => XRefEntry.Free,
                };
                rows.TryAdd((int)number, entry);
            }
        }

        return rows;
    }

    /// <summary>Reads a big-endian field of <paramref name="width"/> bytes, at most eight, at <paramref name="cursor"/>.</summary>
    private static long Field(ReadOnlySpan<byte> data, ref int cursor, int width)
    {
        var value = 0L;

        for (var i = 0; i < width; i++)
        {
            value = (value << 8) | data[cursor++];
        }

        return value;
    }
}
