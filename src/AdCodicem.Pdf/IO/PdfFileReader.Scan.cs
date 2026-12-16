using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

internal sealed partial class PdfFileReader
{
    /// <summary>
    /// Gets what the rebuild's scan for objects takes of the file (<see cref="ScanForObjects"/>): a memo made the first time it
    /// is asked for, by scanning the file from its start, and kept for the document's life.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The memo depends on nothing read before it: the scan starts from the file's start, with its own budgets for the
    /// reads that confirm streams' lengths, and indexes nothing. Making it reads the whole file once, the first time it is
    /// asked for, a rebuild run before or not, since a rebuild makes none (<see cref="IndexScannedObjects"/>); it is kept
    /// only once that scan has run to its end, and the source failing the scan leaves none, for the next call to scan
    /// again.
    /// </para>
    /// <para>
    /// It may be asked for while the caller holds a window of the source, and within a load: the scan reads through windows
    /// of its own, each given back before it returns, and no window of a source invalidates another — a source in memory
    /// lends slices of its bytes, one on a file rents each window a buffer of its own (<see cref="PdfFileSource.GetWindow"/>)
    /// —; it loads no object, touches neither the index nor what was read, and reports nothing. A memo past its bound is
    /// not whole (<see cref="ScanMemo.WholeUntil"/>): a caller that has to go without its word at or past there reports the
    /// guard where it does (<see cref="ReachScanMemoBound"/>).
    /// </para>
    /// </remarks>
    internal ScanMemo GetScanMemo()
    {
        if (_scanMemo is { } memo)
        {
            return memo;
        }

        var builder = new ScanMemo.Builder(_guard.Bound(PdfLimit.IndexEntries));
        var trailers = new ScannedTrailers(_guard.Bound(PdfLimit.XRefSectionCount));
        ScanForObjects(builder, redefinitions: null, trailers);
        return _scanMemo = builder.Complete(trailers);
    }

    /// <summary>
    /// Reports that the memo of the scan for objects is not whole, for a caller that has to go without its word at one of
    /// <paramref name="positions"/>, where its bound alone keeps it from answering (<see cref="ScanMemo.IsPastBound"/>):
    /// <see cref="PdfReaderLimits.MaxIndexEntries"/> reached where the first place the memo left out starts
    /// (<see cref="ScanMemo.FullAt"/>), once a document; a document opened to throw on a guard throws each time a caller has
    /// to go without it there. Nothing where the memo is whole, or not made, nor for a place past where a window the source
    /// gave shorter than asked left it whole, which raising the bound would not let it answer for.
    /// </summary>
    /// <remarks>
    /// Nothing else reports the memo's bound: a rebuild scans the file again where the memo is not whole, and serves what it
    /// would have served, so that the bound changes nothing until a caller has to go without the memo's word. The report
    /// counts among no read's guards (<see cref="_guardsReached"/>): the memo tells where places lie, not what they hold, and a
    /// read the caller weighs by the guards it reached is not told that a guard cut its value. Among the guards reported
    /// (<see cref="_limitsReached"/>) it is held under a place no byte of the file has, so that the index's own report of the
    /// bound is made wherever it lies, and a rebuild that withdraws what it reported withdraws this report too, for it to be
    /// made again.
    /// </remarks>
    /// <param name="positions">Where the places the caller goes without the memo's word at start; -1 for none.</param>
    /// <exception cref="PdfLimitExceededException">
    /// The bound keeps the memo from answering at one of <paramref name="positions"/>, and the document was opened to throw on
    /// a guard.
    /// </exception>
    internal void ReachScanMemoBound(ReadOnlySpan<long> positions)
    {
        if (_scanMemo is not { IsWhole: false } memo || _limitsReached.Contains(ScanMemoBoundReported) || !IsAnyPastBound(memo, positions))
        {
            return;
        }

        // Thrown before it is held as reported: a document that throws on a guard throws each time.
        _guard.Reach(
            PdfLimit.IndexEntries,
            _diagnostics,
            $"The scan for objects recorded {CountText.Of(_guard.Bound(PdfLimit.IndexEntries), "object header or keyword", "object headers and keywords")}; those past them were not recorded.",
            memo.FullAt);
        _limitsReached.Add(ScanMemoBoundReported);

        static bool IsAnyPastBound(ScanMemo memo, ReadOnlySpan<long> positions)
        {
            foreach (var position in positions)
            {
                if (memo.IsPastBound(position))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Indexes, for a rebuild, the object headers the scan for objects takes (<see cref="ScanForObjects"/>), and gives where
    /// the trailers it meets lie: from the memo of the scan where one was made that holds every header in the order the scan
    /// takes them, as that scan would; otherwise by scanning the file, which makes no memo.
    /// </summary>
    /// <remarks>
    /// The memo serves the searches near a row and near an offset, which run before a rebuild; once the index is rebuilt it
    /// comes from the scan, and what still asks for the memo makes it (<see cref="GetScanMemo"/>). A rebuild that made one
    /// would make every rebuild pay for a use that rarely comes. A memo whose scan reached
    /// <see cref="PdfReaderLimits.MaxRebuildReadPasses"/> is not taken from: the memo reports nothing, and the rebuild scans
    /// the file again, which reports the guard where its scan reaches it.
    /// </remarks>
    /// <param name="redefinitions">Receives the numbers defined again.</param>
    /// <param name="trailers">Receives where the trailers the scan meets lie.</param>
    /// <returns>The exception a document opened to throw asked for, held until the index is whole; or null.</returns>
    private ExceptionDispatchInfo? IndexScannedObjects(Redefinitions redefinitions, out ScannedTrailers trailers)
    {
        // The rebuild's scan is one stage of the operation under way, a byte a unit: canceled, the rebuild is left to run
        // again, as one the source fails (ADR 61). What the operation was doing before it — the rules of a validation, which
        // a read past the settled index never rebuilds — goes on after, the checks made meanwhile counted.
        var outer = _monitor.Suspend();

        try
        {
            _monitor.Start(PdfProgressStage.Rebuilding, _source.Length);
            var reached = IndexScannedObjectsCore(redefinitions, out trailers);
            _monitor.End(_source.Length);
            return reached;
        }
        finally
        {
            _monitor.Resume(outer);
        }
    }

    /// <summary>Indexes what the scan finds, or what the memo of a whole scan already holds, as <see cref="IndexScannedObjects"/> says.</summary>
    private ExceptionDispatchInfo? IndexScannedObjectsCore(Redefinitions redefinitions, out ScannedTrailers trailers)
    {
        if (_scanMemo is { Trailers: { } noted, InScanOrder: true, ReadsBounded: false } memo)
        {
            ExceptionDispatchInfo? replayed = null;
            trailers = noted;

            foreach (var header in memo.HeadersWithin(0, long.MaxValue))
            {
                IndexScannedHeader(header.Position, header.Number, header.Generation, redefinitions, ref replayed, header.HoldsNoValue);
            }

            return replayed;
        }

        trailers = new ScannedTrailers(_guard.Bound(PdfLimit.XRefSectionCount));
        return ScanForObjects(memo: null, redefinitions, trailers);
    }

    /// <summary>
    /// Takes into a rebuilt index the header the scan took at <paramref name="at"/>: the last definition of a number wins,
    /// under the generation its header gives.
    /// </summary>
    /// <param name="at">Where the header starts.</param>
    /// <param name="number">The number it gives.</param>
    /// <param name="generation">The generation it gives.</param>
    /// <param name="redefinitions">Receives the numbers defined again.</param>
    /// <param name="reached">Receives the exception a document opened to throw asked for.</param>
    /// <param name="holdsNoValue">
    /// Whether the object holds no value, as a memo's replay knows it; null for the scan, which tells it from
    /// <paramref name="piece"/> where it needs to, and for a replayed header the memo's scan could not tell it of, whose
    /// bytes are then read (<see cref="HoldsNoValue"/>).
    /// </param>
    /// <param name="piece">The bytes the scan holds, which may hold the header and what follows it.</param>
    /// <param name="pieceStart">Where <paramref name="piece"/> starts in the file.</param>
    /// <param name="pieceEndsData">Whether <paramref name="piece"/> runs to the end of the file.</param>
    /// <param name="objAt">Where the header's <c>obj</c> keyword starts, as the scan found it.</param>
    private void IndexScannedHeader(
        long at,
        int number,
        int generation,
        Redefinitions redefinitions,
        ref ExceptionDispatchInfo? reached,
        bool? holdsNoValue = null,
        ReadOnlySpan<byte> piece = default,
        long pieceStart = 0,
        bool pieceEndsData = false,
        long objAt = -1)
    {
        // The last definition wins: that is what an incrementally updated file means. Its entry records the generation its
        // header gives, whatever an earlier definition gave (#118). A number the index lacks takes room in it, which it may
        // have no more of.
        var known = _xref.TryGet(number, out _);

        if (known)
        {
            // But a definition that holds no value is no newer object: an update cut right after a header, or a header
            // nothing a load reads as a value follows, would have the rebuild serve null over the readable definition before
            // it (#351). A value read in part still wins: it is what the newest revision wrote.
            var empty = holdsNoValue ?? HoldsNoValue(at, piece, pieceStart, pieceEndsData, objAt);
            redefinitions.Add(number, empty);

            if (empty)
            {
                return;
            }
        }

        if (known || HasRoomInRebuild(at, ref reached))
        {
            _xref.Set(number, XRefEntry.Found(at - _headerOffset, generation));
        }
    }

    /// <summary>
    /// Determines whether the object whose header starts at <paramref name="at"/> holds no value: past its <c>obj</c>
    /// keyword, the white space and comments there lead to nothing that starts a value — the end of the file, a closing
    /// delimiter, a byte none of a value's, a brace, a keyword other than <c>true</c>, <c>false</c> and <c>null</c>, which a
    /// load reads as null —, or to another object's header, whose number a load reads as the value (#351): two integers and
    /// <c>obj</c>, the number and the generation in the range the scan takes a header's in.
    /// </summary>
    /// <remarks>
    /// Told from the first <see cref="NoValueReach"/> bytes from the header, within <see cref="PdfReaderLimits.MaxObjectLength"/>:
    /// from the bytes the scan holds where they reach that far or to the end of the file, from a read of that many bytes
    /// otherwise, so that the answer is the same wherever the scan's piece ends. Undecided there — white space or a comment
    /// that runs on past them —, the object is taken to hold a value, as every definition was. A comment after a header may
    /// hold the headers a scan of a stream's data as the bytes give it takes: lexing it whole for each would read it again
    /// for each header it holds.
    /// </remarks>
    private bool HoldsNoValue(long at, ReadOnlySpan<byte> piece, long pieceStart, bool pieceEndsData, long objAt)
    {
        if (TellNoValueFromPiece(at, piece, pieceStart, pieceEndsData, objAt) is { } told)
        {
            return told;
        }

        var asked = (int)Math.Min(Math.Min(NoValueReach, _guard.Bound(PdfLimit.Object)), _source.Length - at);
        using var window = _source.GetWindow(at, asked);
        return TellNoValue(window.Memory.Span, window.Length < asked || at + window.Length >= _source.Length) ?? false;
    }

    /// <summary>
    /// Tells whether the object whose header starts at <paramref name="at"/> holds no value from the bytes the scan holds
    /// (<see cref="HoldsNoValue"/>), or gives null where they do not reach as far as it reads, nor to the end of the file:
    /// what the scan for the memo notes, which reads nothing more for it (<see cref="ScannedHeader.HoldsNoValue"/>).
    /// Where the scan found the header's <c>obj</c> at <paramref name="objAt"/>, the bytes are lexed from past it: the scan
    /// asks this of every header it takes for the memo, and the header's tokens would be lexed again for each.
    /// </summary>
    private bool? TellNoValueFromPiece(long at, ReadOnlySpan<byte> piece, long pieceStart, bool pieceEndsData, long objAt)
    {
        var reach = (int)Math.Min(NoValueReach, _guard.Bound(PdfLimit.Object));

        if (at < pieceStart || at - pieceStart >= piece.Length)
        {
            return null;
        }

        var held = piece[(int)(at - pieceStart)..];

        if (held.Length < reach && !pieceEndsData)
        {
            return null;
        }

        var span = held[..Math.Min(held.Length, reach)];
        var afterObj = objAt < 0 ? -1 : (int)Math.Min(objAt + ObjKeyword.Length - at, span.Length);
        return TellNoValue(span, pieceEndsData && held.Length <= reach, afterObj) ?? false;
    }

    /// <summary>
    /// Tells whether the object whose header starts <paramref name="span"/> holds no value (<see cref="HoldsNoValue"/>), or
    /// gives null where the tokens that would tell run past it and <paramref name="toEnd"/> says the file goes on.
    /// </summary>
    /// <param name="span">The bytes from the header on.</param>
    /// <param name="toEnd">Whether <paramref name="span"/> runs to the end of the file.</param>
    /// <param name="afterObj">
    /// Where in <paramref name="span"/> the header's <c>obj</c> keyword ends, as the scan found it, capped at its length;
    /// -1 where the header's tokens are to be lexed.
    /// </param>
    private static bool? TellNoValue(ReadOnlySpan<byte> span, bool toEnd, int afterObj = -1)
    {
        // Past obj where the scan says where it ends: the header's tokens are the two integers and obj the scan read them as,
        // and a span they fill leaves the next token at its end, undecided. Otherwise its number, its generation and obj, as
        // the lexer reads them.
        var lexer = new PdfLexer(span, Math.Max(afterObj, 0));

        for (var token = afterObj >= 0 ? 3 : 0; token < 3; token++)
        {
            var read = lexer.Read();

            if (!toEnd && read.End >= span.Length)
            {
                return null;
            }

            if (token < 2 ? read.Kind != PdfTokenKind.Integer : !read.IsKeyword(ObjKeyword))
            {
                return false;
            }
        }

        if (StartsCompositeValue(span, lexer.Position))
        {
            return false;
        }

        var next = lexer.Read();

        if (!toEnd && next.End >= span.Length)
        {
            return null;
        }

        // A value starts with a number, a name, a string, an array's or a dictionary's opening, or true, false or null; a load
        // reads anything else there as null — the end of the file, a closing delimiter, a byte none of a value's, a brace, any
        // other keyword: endobj, trailer, xref, stream.
        switch (next.Kind)
        {
            case PdfTokenKind.Real or PdfTokenKind.Name or PdfTokenKind.LiteralString or PdfTokenKind.HexString or
                PdfTokenKind.ArrayStart or PdfTokenKind.DictionaryStart:
                return false;

            case PdfTokenKind.Keyword:
                return !next.IsKeyword("true"u8) && !next.IsKeyword("false"u8) && !next.IsKeyword("null"u8);

            case PdfTokenKind.Integer:
                // An integer is a value but where it starts another object's header, two integers and obj, which a load
                // reads its number of as the value: no value this definition wrote. A pair the scan would take for no header
                // (ReadHeaderBackwards) is the definition's value.
                var generation = lexer.Read();
                var keyword = generation.Kind == PdfTokenKind.Integer ? lexer.Read() : generation;

                if (!toEnd && keyword.End >= span.Length)
                {
                    return null;
                }

                return generation.Kind == PdfTokenKind.Integer && keyword.IsKeyword(ObjKeyword) &&
                    next.Integer is > 0 and <= PdfObjectId.MaxNumber && generation.Integer is >= 0 and <= PdfObjectId.MaxGeneration;

            default:
                return true;
        }
    }

    /// <summary>
    /// Determines whether the first byte past the white space at <paramref name="at"/> opens a string, a name, an array or a
    /// dictionary: a value however it goes on, which that byte tells without lexing it, for <see cref="TellNoValue"/>, and
    /// for the scan for the memo, which asks whether every header it takes holds no value (#438).
    /// </summary>
    private static bool StartsCompositeValue(ReadOnlySpan<byte> span, int at)
    {
        while (at < span.Length && PdfCharacters.IsWhitespace(span[at]))
        {
            at++;
        }

        return at < span.Length && span[at] is (byte)'(' or (byte)'/' or (byte)'[' or (byte)'<';
    }

    /// <summary>
    /// Scans the file for every object header it holds outside another object, read once each, to its end, and records what
    /// it takes: for a rebuild, the headers into the index, the last definition of a number winning, under the generation its
    /// header gives (<see cref="IndexScannedHeader"/>); or, for a memo, each header and each <c>xref</c> keyword with how it
    /// took them; and, for the trailers a rebuild merges, where each <c>trailer</c> keyword and each cross-reference stream it
    /// takes lies, and, for what later updates deleted, where each classic table's <c>xref</c> keyword lies (#815).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scan reads the file forward, a piece of <see cref="ScanChunkSize"/> bytes at a time, the last byte of a piece
    /// read only to tell an <c>obj</c>, an <c>xref</c> or a <c>trailer</c> that ends the bytes searched from a longer word; a
    /// keyword that runs past the bytes searched is the next piece's to find whole, each search resuming as far back as such
    /// a keyword starts. A header is read back from its <c>obj</c> as a load lexes it (<see cref="ReadHeaderBackwards"/>);
    /// one whose walk reaches the start of the piece undecided is read again from further back, as far as it takes: where a
    /// piece starts changes nothing of what the scan takes (#171, #358). The reads that tell a stream from an intact one
    /// count only what they read past the bytes the scan holds (<see cref="StartsStreamWithin"/>): where a piece ends
    /// changes what they spend of their own budget (<see cref="MemoKindReadPasses"/>), and, once it nears its bound, how
    /// the memo counts the places in the data of the streams after them, never what the scan takes (#361). The reads that
    /// confirm an indirect length count every byte they search, from the piece or from the file
    /// (<see cref="FindLengthHeader"/>), and so do the sweeps for the memo's kinds (<see cref="SweepForKinds"/>): where a
    /// piece ends changes nothing of what they spend.
    /// </para>
    /// <para>
    /// Each object the scan takes is delimited as a load reads it (<see cref="DelimitObject"/>): its value, the strings
    /// and comments it holds among it, and, for a stream whose length an <c>endstream</c> confirms, its data — a direct
    /// <c>/Length</c>, or an indirect one whose object the file's bytes give, one of the last values the scan passed or a
    /// header past the data's first <c>endstream</c> (<see cref="ConfirmIndirectLength"/>, #363) —, and the data that
    /// starts with a file's header, up to where that file's bytes end it, whatever its length says
    /// (<see cref="AttachedFileEnd"/>, #512). What lies within is the object's, and the scan goes on past it: a header or a keyword there — an attached file's own objects written as
    /// they are, a trailer its text spells, a string that quotes a header within a line — is none (#171). A string that
    /// runs past its object's end — an unbalanced parenthesis left unescaped, which runs it into the next objects, an
    /// object header at a line's start within it (#357), or the end of a cut file — delimits nothing
    /// (<see cref="IsRunaway"/>). A stream whose length the scan does not confirm, as far as the bytes tell
    /// (<see cref="ConfirmStream"/>) — no length, a direct one no <c>endstream</c> follows, an indirect one
    /// whose object it does not find or whose length no <c>endstream</c> follows — has its data read as the bytes give it
    /// up to its first <c>endstream</c>, comments unread, the headers and keywords there taken
    /// (<see cref="ScannedPlaceKind.Raw"/>), whatever its length says: a length the scan cannot confirm may be no length
    /// of the stream's — a direct one in the bytes an attached file spells, an indirect one whose object the scan reads in
    /// the file's bytes, an older revision's or an attached file's —, and changes only how the memo counts the places the
    /// scan takes. Once the reads that confirm direct lengths have read as much as
    /// <see cref="PdfReaderLimits.MaxRebuildReadPasses"/> lets them, the scan reads such data as an intact stream's
    /// instead, up to its first <c>endstream</c>, nothing taken there (#361): the streams an attached file's bytes spell
    /// there would otherwise go on spending them. The reads that confirm indirect lengths have an internal bound of their
    /// own (<see cref="LengthSearchReadPasses"/>), past which a stream is read as before they existed. Where the bytes show
    /// that no <c>endstream</c> follows such a length, the memo holds what the scan takes past where a load ends the data
    /// as taken between objects, as a scan between objects would take it, a header or a keyword that a comment or a string
    /// between objects holds there, swept from that end, held as taken in the data (<see cref="KindAt"/>, <see cref="TakeCleanSwept"/>):
    /// past where <see cref="DataEndWithoutEndStream"/> says, for a direct <c>/Length</c>; for an indirect one, once its
    /// object, read in the file's bytes, shows it (<see cref="EndDataAtLengthObject"/>, <see cref="EndDataWithLength"/>),
    /// or, for one whose object the scan never reads, past where a load ends the data without a length, or past an
    /// <c>xref</c> or a <c>trailer</c> keyword that starts its line before it (<see cref="EndAwaitedData"/>); past where the
    /// scan stops reading the data as the bytes give them too, on that line. The data of an attached file — a
    /// stream of <c>/Type /EmbeddedFile</c>, or data that starts with a file's header (<see cref="StartsAttachedFile"/>) —
    /// holds objects of its own: no length's object is read inside it, it ends the wait for another stream's, and its
    /// places stay held as taken in it but where its own length's object, met outside it, shows where it ends
    /// (<see cref="EndAttachedData"/>). Near a lost <c>endstream</c>, some places of hand-made shapes stay held as the scan
    /// took them, the scan not learning where a load ends the data (#503). An object the scan
    /// cannot delimit has what follows its header read as the bytes give it, and the headers within what its delimiting
    /// read are taken undelimited, so that no byte is lexed for one object after another. Between objects, a comment or
    /// a string runs to the end of its line, and a header or a keyword that starts inside one is none
    /// (<see cref="SweepLine"/>). A keyword counts as a whole token (<see cref="NoteTrailerKeyword"/>,
    /// <see cref="NoteXRefKeyword"/>).
    /// </para>
    /// <para>
    /// The index takes object numbers as the file gives them, as many as <see cref="PdfReaderLimits.MaxIndexEntries"/>
    /// lets it; past that, a header for a number it holds still replaces its entry, so that the newest definition wins
    /// whatever came before it, and one for a number it lacks is left out. A number defined again takes no room, so a file
    /// that repeats one header millions of times hides nothing behind them. A header no load of its object could read whole
    /// within <see cref="PdfReaderLimits.MaxObjectLength"/> is the guard's, which a rebuild's scan reports at the first it
    /// leaves out, and none of the index's (<see cref="LoadReadsHeader"/>, #432). The scan's time follows the file's length:
    /// each byte is searched, swept and walked back over a bounded number of times, and what it keeps the index's bound and
    /// the memo's (<see cref="ScanMemo"/>). A scan for a memo stops at the first place the memo can no longer hold.
    /// </para>
    /// </remarks>
    /// <param name="memo">Receives what the scan takes; null for a rebuild's scan.</param>
    /// <param name="redefinitions">Receives the numbers defined again, for a rebuild's scan; null for a scan for a memo, which
    /// indexes nothing.</param>
    /// <param name="trailers">Receives where the trailers the scan meets lie.</param>
    /// <returns>The exception a document opened to throw asked for, held until the index is whole; or null.</returns>
    private ExceptionDispatchInfo? ScanForObjects(ScanMemo.Builder? memo, Redefinitions? redefinitions, ScannedTrailers trailers)
    {
        ExceptionDispatchInfo? reached = null;
        var scan = new ScanState(memo, trailers);
        _scanGapBytes = _scanLengthBytes = _scanKindBytes = 0;

        while (scan.Resume < _source.Length)
        {
            // A rebuild's scan is checked a piece at a time and reports how far it has read (ADR 61). A scan for a memo, asked
            // for from within loads whose cancellation is not proved to leave the document as an uninterrupted one would,
            // checks nothing yet (#620).
            if (memo is null)
            {
                _monitor.Advance(scan.Resume);
            }

            var windowStart = Math.Max(0, scan.Resume - ScanLead);
            var asked = (int)Math.Min(ScanChunkSize, _source.Length - windowStart);
            using var window = _source.GetWindow(windowStart, asked);
            var span = window.Memory.Span;

            // A window shorter than asked holds the end of the data, as every window does. Elsewhere its last byte is read
            // only as the byte after a keyword that ends the bytes searched.
            var endsData = span.Length < asked || windowStart + span.Length >= _source.Length;
            var searchEnd = endsData ? span.Length : span.Length - 1;
            var objFrom = (int)(scan.ObjFrom - windowStart);
            var trailerFrom = (int)(scan.TrailerFrom - windowStart);
            var jumped = false;

            // The next obj, trailer and xref keyword in the bytes searched, each found once and kept until the search passes
            // it: -1 when none lies past where its search stands, -2 before the first search. The search for xref keywords keeps
            // where it stands in the scan's state.
            var objAt = -2;
            var trailerAt = -2;
            scan.StartPiece(windowStart, span.Length, asked);

            while (true)
            {
                if (objAt != -1 && objAt < objFrom)
                {
                    objAt = objFrom < searchEnd ? span[objFrom..searchEnd].IndexOf(ObjKeyword) : -1;
                    objAt = objAt < 0 ? -1 : objFrom + objAt;
                }

                if (trailerAt != -1 && trailerAt < trailerFrom)
                {
                    trailerAt = trailerFrom < searchEnd ? span[trailerFrom..searchEnd].IndexOf(TrailerKeyword) : -1;
                    trailerAt = trailerAt < 0 ? -1 : trailerFrom + trailerAt;
                }

                if (scan.PieceXRefAt != -1)
                {
                    if (scan.PieceXRefAt < scan.PieceXRefFrom)
                    {
                        scan.PieceXRefAt = scan.PieceXRefFrom < searchEnd ? span[scan.PieceXRefFrom..searchEnd].IndexOf(XRefKeyword) : -1;
                        scan.PieceXRefAt = scan.PieceXRefAt < 0 ? -1 : scan.PieceXRefFrom + scan.PieceXRefAt;
                    }

                    if (scan.PieceXRefAt >= 0 && (objAt < 0 || scan.PieceXRefAt < objAt) && (trailerAt < 0 || scan.PieceXRefAt < trailerAt))
                    {
                        if (!NoteXRefKeyword(span, windowStart, scan.PieceXRefAt, ref scan, trailers, memo))
                        {
                            return reached;
                        }

                        scan.PieceXRefFrom = scan.PieceXRefAt + XRefKeyword.Length;
                        continue;
                    }
                }

                if (trailerAt >= 0 && (objAt < 0 || trailerAt < objAt))
                {
                    if (!NoteTrailerKeyword(span, windowStart, trailerAt, ref scan, trailers, memo))
                    {
                        return reached;
                    }

                    trailerFrom = trailerAt + TrailerKeyword.Length;
                    continue;
                }

                if (objAt < 0)
                {
                    break;
                }

                objFrom = objAt + ObjKeyword.Length;
                trailerFrom = Math.Max(trailerFrom, objFrom);

                // A header starts no further back than where the object before it ends, from where a load's lexer reads
                // tokens anew, as from the start of the file: the window is walked from there when it holds it.
                var floor = (int)Math.Clamp(scan.TokensFrom - windowStart, 0, objAt);
                var walk = ReadHeaderBackwards(
                    span[floor..], objAt - floor, startsData: windowStart + floor == scan.TokensFrom, signsBeforeUnknown: false, out var number, out var generation, out var headerStart, out _);
                var at = windowStart + floor + headerStart;

                if (walk == HeaderWalk.Undecided)
                {
                    walk = ReadHeaderFurtherBack(windowStart + objAt, scan.TokensFrom, memo, out number, out generation, out at);
                }

                if (walk != HeaderWalk.Header || IsHidden(span, windowStart, at, ref scan))
                {
                    continue;
                }

                if (memo is null)
                {
                    if (!LoadReadsHeader(at, windowStart + objAt))
                    {
                        ReachObjectGuardAtHeader(at, number, ref reached);
                        continue;
                    }

                    IndexScannedHeader(
                        at, number, generation, redefinitions!, ref reached, piece: span, pieceStart: windowStart, pieceEndsData: endsData, objAt: windowStart + objAt);
                }
                else if (!memo.TryAddHeader(
                    at,
                    number,
                    generation,
                    KindAt(span, windowStart, at, ref scan, ahead: false),
                    scan.TokensFrom,
                    StartsCompositeValue(span, objAt + ObjKeyword.Length) ? false : TellNoValueFromPiece(at, span, windowStart, endsData, windowStart + objAt)))
                {
                    return reached;
                }

                // A header within what the delimiting of an object it could not delimit read is not delimited again.
                var extent = default(ObjectExtent);

                if (at >= scan.UndelimitedUntil)
                {
                    extent = DelimitObject(at, span, windowStart, endsData, ref scan);
                }

                if (extent.CrossReferenceStream)
                {
                    if (at >= scan.AttachedUntil)
                    {
                        trailers.Streams.Add(at);
                    }

                    scan.ValuesFloor = scan.ValuesPassed;
                }

                // Once the reads that confirm direct lengths have read all they may, the data of each stream the scan cannot
                // confirm is read as an intact stream's, up to its first endstream (#361): the guard is reported at the first
                // such stream, once a scan, whatever its data holds.
                var intact = extent.Kind == ExtentKind.UnconfirmedStream && _scanGapBytes >= ScanReadBound;

                if (intact && !scan.ReadsBounded)
                {
                    scan.ReadsBounded = true;
                    ReachScanReadBound(extent.DataStart, memo, ref reached);
                }

                if (!scan.Passed(extent, intact, this, span, windowStart))
                {
                    continue;
                }

                // The index stops short of the file only where data the scan left unread holds a header it would have taken:
                // at the first such stream's, up to the endstream its passing found.
                if (intact && memo is null && _rebuildReadsBoundedAt < 0 && HoldsHeader(extent.DataStart, scan.EndStreamAt))
                {
                    _rebuildReadsBoundedAt = extent.DataStart;
                }

                // An object the sweep for the memo's kinds took between objects is passed by it, as the scan's own sweep
                // passes one. Written with neither a pattern nor a tuple, whose temporaries count among the loop's locals
                // (ScanState.PieceXRefAt).
                if (scan.KindCleanAt == at && (extent.Kind == ExtentKind.Value || extent.Kind == ExtentKind.Stream) &&
                    extent.End > scan.KindSweptTo)
                {
                    scan.KindSweptTo = extent.End;
                    scan.KindLine = LineState.Tokens;
                    scan.KindDepth = 0;
                }

                // The scan goes on past the object: within this window where its end lies within the bytes searched, from
                // the next window otherwise.
                if (scan.ObjFrom - windowStart <= searchEnd)
                {
                    objFrom = (int)(scan.ObjFrom - windowStart);
                    trailerFrom = scan.PieceXRefFrom = objFrom;
                    continue;
                }

                jumped = true;
                break;
            }

            if (endsData && !jumped)
            {
                if (windowStart + span.Length < _source.Length)
                {
                    memo?.EndAt(windowStart + span.Length, scan.TokensFrom);
                }

                break;
            }

            if (!jumped)
            {
                // A keyword that starts within the bytes searched but runs past them is the next window's to find, which reads it
                // whole. The searches for trailer and xref follow the search for obj only past the objects the scan passes, so
                // that the next piece does not move them past such a keyword: each resumes at most a few bytes before where
                // that piece's search for obj does, within the bytes it reads before it.
                scan.ObjFrom = windowStart + Math.Max(objFrom, searchEnd - (ObjKeyword.Length - 1));
                scan.TrailerFrom = windowStart + Math.Max(trailerFrom, searchEnd - (TrailerKeyword.Length - 1));
                scan.XRefFrom = windowStart + Math.Max(scan.PieceXRefFrom, searchEnd - (XRefKeyword.Length - 1));
            }

            scan.Resume = Math.Min(scan.ObjFrom, scan.TrailerFrom);
        }

        // Once the file is read, only the kinds of what a memo took change: a rebuild's scan has taken its headers.
        EndAwaitedData([], 0, ref scan);
        return reached;
    }

    /// <summary>
    /// Gets how many bytes the scan may read to confirm streams' direct lengths (<see cref="_scanGapBytes"/>):
    /// <see cref="PdfReaderLimits.MaxRebuildReadPasses"/> times the length of the file.
    /// </summary>
    private long ScanReadBound => Passes(_guard.Bound(PdfLimit.RebuildReads), _source.Length);

    /// <summary>
    /// Gets how many bytes the scan may read to decide only the memo's kinds (<see cref="_scanKindBytes"/>):
    /// <see cref="MemoKindReadPasses"/> times the length of the file, as the loads' searches bound theirs — a source that
    /// says it holds more than a quarter of what a position can name wraps the product into a bound already spent, which
    /// leaves the kinds as they are.
    /// </summary>
    private long MemoKindReadBound => MemoKindReadPasses * _source.Length;

    /// <summary>
    /// Gets how many bytes the scan may read to confirm streams' indirect lengths (<see cref="_scanLengthBytes"/>):
    /// <see cref="LengthSearchReadPasses"/> times the length of the file, held at the most a position can name.
    /// </summary>
    private long LengthSearchReadBound => Passes(LengthSearchReadPasses, _source.Length);

    /// <summary>
    /// Gives <paramref name="passes"/> times <paramref name="length"/>, held at <see cref="long.MaxValue"/>: a source may say
    /// it holds as many bytes as a position can name, which a product would overflow into a bound already spent.
    /// </summary>
    private static long Passes(int passes, long length) => length > long.MaxValue / passes ? long.MaxValue : passes * length;

    /// <summary>
    /// Reports, for a rebuild's scan, that its reads past streams' direct lengths reached
    /// <see cref="PdfReaderLimits.MaxRebuildReadPasses"/> where the data of the stream that starts at
    /// <paramref name="position"/> is read as an intact stream's for it, and holds the exception a document opened to throw
    /// asked for in <paramref name="reached"/>, unless one is held already: the rebuild finishes first. A scan for the memo,
    /// which reports nothing, notes it in the memo instead (<see cref="ScanMemo.Builder.ReadsBounded"/>).
    /// </summary>
    /// <remarks>
    /// The report counts among no read's guards (<see cref="_guardsReached"/>): the scan's reads decide where places lie,
    /// not what a value holds, and a load that set the rebuild off is not told that a guard cut its value. The index stops
    /// short of the file only once data left unread holds a header the scan would have taken
    /// (<see cref="_rebuildReadsBoundedAt"/>): what it lacks is then the guard's, as where it filled, whether the file holds
    /// such an object unknown (<see cref="ObjectPresence.Unindexed"/>), and a read of one throws again where the guard was
    /// reported (<see cref="_rebuildReadsReportedAt"/>). A rebuild the source fails withdraws the report with the rest of
    /// what it reported, and the rebuild run again scans, and reports, again.
    /// </remarks>
    private void ReachScanReadBound(long position, ScanMemo.Builder? memo, ref ExceptionDispatchInfo? reached)
    {
        if (memo is not null)
        {
            memo.ReadsBounded = true;
            return;
        }

        _rebuildReadsReportedAt = position;

        try
        {
            _guard.Reach(PdfLimit.RebuildReads, _diagnostics, RebuildReadsMessage(), position);
        }
        catch (PdfLimitExceededException exception)
        {
            reached ??= ExceptionDispatchInfo.Capture(exception);
        }
    }

    /// <summary>Says that the rebuild's scan reached <see cref="PdfReaderLimits.MaxRebuildReadPasses"/>.</summary>
    private string RebuildReadsMessage()
    {
        var passes = _guard.Bound(PdfLimit.RebuildReads);
        var read = passes == 1 ? "the length of the file" : string.Create(CultureInfo.InvariantCulture, $"{passes} times the length of the file");
        return $"Past streams' direct lengths, the scan for objects read {read}; the data of each stream it could not confirm after that was read up to its first endstream, the object headers there not taken.";
    }

    /// <summary>
    /// Determines whether the file holds, from <paramref name="from"/> up to <paramref name="to"/>, an object header the scan
    /// would take were it to read that data as the bytes give it: an <c>obj</c> keyword from which it would read a header
    /// back (<see cref="ReadHeaderBackwards"/>), from no further back than <paramref name="from"/>, where it would read
    /// tokens anew. An <c>obj</c> no header precedes — a word in a comment or a string — holds none.
    /// </summary>
    /// <remarks>
    /// Read in windows of <see cref="ScanChunkSize"/> bytes, from <paramref name="from"/> to the byte at
    /// <paramref name="to"/>, each overlapping the one before by a keyword and the byte after it, and searched from its
    /// second byte: a keyword at its first the window before judged, which held the byte after it (#388). A walk back goes
    /// no further than the window it lies in, and one that reaches the start of a window past <paramref name="from"/>
    /// undecided is taken as a header, which may start before it. The scan asks only until one answers, once a rebuild, of
    /// the data of streams it reads as intact, which their passing has already searched for their <c>endstream</c>: no more
    /// than that data is read again, and the walks in a window read it a bounded number of times.
    /// </remarks>
    private bool HoldsHeader(long from, long to)
    {
        var position = from;
        var stop = Math.Min(to + 1, _source.Length);

        while (position < stop)
        {
            var asked = (int)Math.Min(ScanChunkSize, stop - position);
            using var window = _source.GetWindow(position, asked);
            var bytes = window.Memory.Span;
            var index = position == from ? 0 : 1;

            while (index < bytes.Length && bytes[index..].IndexOf(ObjKeyword) is var found and >= 0)
            {
                index += found;
                var after = index + ObjKeyword.Length;

                // A keyword whose next byte the window does not hold is the next window's to read, but at the file's end.
                if (position + after <= to && (after < bytes.Length || position + after >= _source.Length) &&
                    ReadHeaderBackwards(bytes, index, startsData: position == from, signsBeforeUnknown: false, out _, out _, out _, out _) != HeaderWalk.None)
                {
                    return true;
                }

                index++;
            }

            if (bytes.Length < asked || position + bytes.Length >= stop)
            {
                return false;
            }

            position += bytes.Length - (ObjKeyword.Length + 1);
        }

        return false;
    }

    /// <summary>
    /// Reads again, from further back, the header of the <c>obj</c> keyword at <paramref name="objPosition"/> whose walk back
    /// reached the start of the piece the scan read it in undecided: the bytes before it are read in windows eight times
    /// larger each time, until the walk decides or reaches <paramref name="tokensFrom"/>. Only a walk across white space,
    /// digits and lines that hold nothing but a comment reaches that far, which ends at the keyword before it.
    /// </summary>
    /// <remarks>
    /// A header starts no further back than <paramref name="tokensFrom"/>, where the last object the scan took ends and a
    /// load's lexer reads tokens anew, as from the start of the data: before it lies that object. The walk reads as far
    /// back as that, as a walk within one piece reads back to where that object ends in it, however long the header's line
    /// runs from there: the bytes it reads back from its <c>obj</c> are bounded by what a piece holds, or by
    /// <see cref="PdfReaderLimits.MaxObjectLength"/> where that is more, and by what one window can hold with the keyword
    /// and the byte after it — none where the keyword ends the file (#353) —, so that a header a piece holding the object
    /// before it reads is read wherever the piece starts (#358), and the windows the walk reads weigh no more than the
    /// scan's other reads; one whose walk runs back past that bound is none. A walk stops at the first byte that is none of
    /// a header's, the keyword before it at the furthest, and its windows, each eight times the one before, read at most
    /// about nine times the bytes it crosses, or the stretch back to <paramref name="tokensFrom"/>: walks that start at
    /// different keywords cross different bytes, and at most a few start in each piece. A window the source gives shorter
    /// than asked holds the end of the data (#52), which the keyword then lies past: the walk ends there with no header,
    /// and the scan goes on past the keyword, a memo whole only before <paramref name="tokensFrom"/>, where the header it
    /// did not read may start (<see cref="ScanMemo.Builder.EndAt"/>).
    /// </remarks>
    /// <param name="objPosition">Where the keyword starts in the file.</param>
    /// <param name="tokensFrom">Where the bytes the scan's last object left to read anew start.</param>
    /// <param name="memo">Receives where the data a short window holds ends; null for a rebuild's scan.</param>
    /// <param name="number">The object number the header gives.</param>
    /// <param name="generation">The generation the header gives.</param>
    /// <param name="at">Where the header starts in the file.</param>
    private HeaderWalk ReadHeaderFurtherBack(
        long objPosition, long tokensFrom, ScanMemo.Builder? memo, out int number, out int generation, out long at)
    {
        var end = Math.Min(_source.Length, objPosition + ObjKeyword.Length + 1);
        var bound = Math.Min(Math.Min(Math.Max(_guard.Bound(PdfLimit.Object), ScanChunkSize), Array.MaxLength - (end - objPosition)), objPosition - tokensFrom);
        var before = (long)ScanLead;

        while (true)
        {
            before = Math.Min(bound, before * 8);
            var start = objPosition - before;
            using var window = _source.GetWindow(start, (int)(end - start));

            if (window.Length < end - start)
            {
                memo?.EndAt(start + window.Length, tokensFrom);
                number = generation = 0;
                at = -1;
                return HeaderWalk.None;
            }

            var walk = ReadHeaderBackwards(
                window.Memory.Span, (int)before, startsData: start == tokensFrom, signsBeforeUnknown: false, out number, out generation, out var headerStart, out _);
            at = start + headerStart;

            if (walk != HeaderWalk.Undecided)
            {
                return walk;
            }

            if (before >= bound)
            {
                return HeaderWalk.None;
            }
        }
    }

    /// <summary>
    /// Determines whether a load of an object from the header whose number starts at <paramref name="at"/> reads that header
    /// whole within <see cref="PdfReaderLimits.MaxObjectLength"/>: its <c>obj</c>, at <paramref name="objPosition"/>, and the
    /// byte after it, which tells the keyword from a longer word, or the end of the file there. A rebuild's scan indexes no
    /// other header, whose object no load could read where the index would place it, and reports the guard at the first it
    /// leaves out instead (<see cref="ReachObjectGuardAtHeader"/>, #432); a scan for the memo holds it, which a search near
    /// a row that takes it loads, reaching the guard there.
    /// </summary>
    private bool LoadReadsHeader(long at, long objPosition) =>
        Math.Min(_source.Length, objPosition + ObjKeyword.Length + 1) - at <= _guard.Bound(PdfLimit.Object);

    /// <summary>
    /// Reports, for a rebuild's scan, that <see cref="PdfReaderLimits.MaxObjectLength"/> keeps the header of object
    /// <paramref name="number"/> that starts at <paramref name="at"/> out of the index (<see cref="LoadReadsHeader"/>), at the
    /// first such header the scan meets, once a rebuild, the report saying that the later ones are left out too; and holds
    /// the exception a document opened to throw asked for in <paramref name="reached"/>: the rebuild finishes first.
    /// </summary>
    /// <remarks>
    /// A file may hold such headers by the million, each left out: the one report keeps what the document holds of its
    /// reports, and the exceptions a document opened to throw makes, from growing with them, each header after the first
    /// costing a comparison (<see cref="_headerLeftOutAt"/>, kept for the index's life, a lookup of an object the index lacks
    /// answered with the guard then, <see cref="NotIndexed"/>). A load that reached the guard at the first such header from a
    /// row before the rebuild reported it there, which the scan does not report again, nor any later header: which headers
    /// the document names does not depend on what was read before. The report counts among no read's guards
    /// (<see cref="_guardsReached"/>), as the scan's own bound does (<see cref="ReachScanReadBound"/>); a rebuild the source
    /// fails withdraws it with the rest of what it reported, and the rebuild run again reports again.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReachObjectGuardAtHeader(long at, int number, ref ExceptionDispatchInfo? reached)
    {
        if (_headerLeftOutAt >= 0)
        {
            return;
        }

        _headerLeftOutAt = at;
        _headerLeftOutNumber = number;

        if (_limitsReached.Contains((PdfLimit.Object, at)))
        {
            return;
        }

        try
        {
            _guard.Reach(PdfLimit.Object, _diagnostics, HeaderLeftOutMessage(), at);
            _limitsReached.Add((PdfLimit.Object, at));
        }
        catch (PdfLimitExceededException exception)
        {
            reached ??= ExceptionDispatchInfo.Capture(exception);
        }
    }

    /// <summary>
    /// Says that <see cref="PdfReaderLimits.MaxObjectLength"/> kept the header at <see cref="_headerLeftOutAt"/>, and any
    /// later one as long, out of the rebuilt index.
    /// </summary>
    private string HeaderLeftOutMessage()
    {
        var bound = PdfLimitGuard.FormatLength(_guard.Bound(PdfLimit.Object));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"The header of object {_headerLeftOutNumber} runs past {bound} from its number; the rebuilt index leaves it out, and any later header as long.");
    }

    /// <summary>
    /// Notes the <c>trailer</c> keyword at <paramref name="keyword"/> in the window, for the rebuild to merge the dictionary
    /// after it, and counts it in the memo: a keyword a load lexes as one, which neither a regular character nor a comment
    /// around it makes part of a longer word or of a comment. No stream's indirect length is read from the values the scan
    /// passed before it (<see cref="ScanState.ValuesFloor"/>, <see cref="TryReadLastValue"/>).
    /// </summary>
    /// <remarks>
    /// Kept out of the scan's loop, which meets a <c>trailer</c> keyword about once a file: inlined, with the sweep it asks
    /// whether a comment or a string holds the keyword, it took the locals that left the lexer of
    /// <see cref="HeaderNumbers.TakeLine"/> out of the loop's optimized compiles, as the compiler of the 10.0.4xx SDK wrote
    /// the loop, for the reason given at <see cref="ScanState.PieceXRefAt"/> (#374). A file dense with <c>trailer</c>
    /// keywords pays the call for each, about a tenth of its scan.
    /// </remarks>
    /// <returns>False where the memo can hold the keyword no more; true otherwise.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool NoteTrailerKeyword(
        ReadOnlySpan<byte> span, long windowStart, int keyword, ref ScanState scan, ScannedTrailers trailers, ScanMemo.Builder? memo)
    {
        var end = keyword + TrailerKeyword.Length;

        if ((keyword > 0 && PdfCharacters.IsRegular(span[keyword - 1])) ||
            (end < span.Length && PdfCharacters.IsRegular(span[end])) ||
            IsHidden(span, windowStart, windowStart + keyword, ref scan))
        {
            return true;
        }

        if (windowStart + keyword >= scan.AttachedUntil)
        {
            trailers.Keywords.Add(windowStart + end);
        }

        scan.ValuesFloor = scan.ValuesPassed;
        return memo?.TryAddTrailer(windowStart + keyword, scan.TokensFrom) ?? true;
    }

    /// <summary>
    /// Notes the <c>xref</c> keyword at <paramref name="keyword"/> in the window, where a classic table starts, for the
    /// rebuild to read its rows again (<see cref="ScannedTrailers.Tables"/>, #815), and records it in the memo: a token a
    /// load lexes from there, outside a comment or a string between objects, or taken as the bytes give it
    /// (<see cref="ScannedPlaceKind.Raw"/>). One within an attached file's data is the memo's alone, as a <c>trailer</c>
    /// keyword there is (<see cref="ScanState.AttachedUntil"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A token starts at the keyword where the byte before it ends one, as a header's number starts
    /// (<see cref="PdfCharacters.EndsToken"/>) — white space, or a delimiter that ends a token or stands alone —, or ends the
    /// end-of-file marker a writer glues an update to, and no regular character follows it: the end of <c>startxref</c>, a
    /// name <c>/xref</c> and the word <c>xrefs</c> are none: the search near an offset tries no place the memo does not
    /// hold (<see cref="CheckPlace"/>).
    /// </para>
    /// <para>
    /// Whether a comment or a string holds it is swept apart from the sweep the headers and the <c>trailer</c> keywords are
    /// told by (<see cref="IsHiddenAhead"/>): a header whose comment between its tokens holds the keyword is told as it was
    /// before the scan looked for it.
    /// </para>
    /// <para>
    /// Kept out of the scan's loop, for the reason the search for these keywords keeps where it stands in the scan's state
    /// (<see cref="ScanState.PieceXRefAt"/>).
    /// </para>
    /// </remarks>
    /// <returns>False where the memo can hold the keyword no more; true otherwise, and always for a rebuild's scan.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool NoteXRefKeyword(
        ReadOnlySpan<byte> span, long windowStart, int keyword, ref ScanState scan, ScannedTrailers trailers, ScanMemo.Builder? memo)
    {
        var end = keyword + XRefKeyword.Length;

        // A keyword at the window's first byte starts the data: elsewhere the window holds the bytes before it, read from
        // before where the search resumes.
        if ((keyword > 0 && !PdfCharacters.EndsToken(span[keyword - 1]) && !EndsEndOfFileMarker(span, keyword - 1)) ||
            (end < span.Length && PdfCharacters.IsRegular(span[end])))
        {
            return true;
        }

        var position = windowStart + keyword;

        if (position >= scan.RawUntil && IsHiddenAhead(span, windowStart, position, ref scan))
        {
            return true;
        }

        if (position >= scan.AttachedUntil)
        {
            trailers.AddTable(position);
        }

        return memo?.TryAddXRefKeyword(position, KindAt(span, windowStart, position, ref scan, ahead: true), scan.TokensFrom) ?? true;
    }

    /// <summary>
    /// Determines whether <paramref name="position"/> lies in a comment or a string between objects, as a load lexes its
    /// line (<see cref="LineState"/>), the scan sweeping the bytes between where it last stood and there. Within the data
    /// of a stream whose length the scan could not confirm, up to its first <c>endstream</c>
    /// (<see cref="ScanState.RawUntil"/>), nothing is, whatever that length says: a direct one, or an indirect one whose
    /// object a scan for a memo reads in the file's bytes, which it looks for here first
    /// (<see cref="EndDataAtLengthObject"/>), changes only how the memo holds what the scan takes
    /// (<see cref="ScanState.KindUntil"/>). A position the sweep has passed — the start of a header whose tokens a comment
    /// that holds another header or a <c>trailer</c> keyword parts, the sweep moved into that comment for it — is judged from
    /// its own line (<see cref="IsHiddenOnItsLine"/>), the sweep left where it stands (#358).
    /// </summary>
    private bool IsHidden(ReadOnlySpan<byte> span, long windowStart, long position, ref ScanState scan)
    {
        if (scan.LengthObject >= 0 || scan.PendingFrom >= 0)
        {
            EndDataAtLengthObject(span, windowStart, position, ref scan);
        }

        if (position < scan.RawUntil)
        {
            return false;
        }

        if (position < scan.SweptTo)
        {
            return IsHiddenOnItsLine(span, windowStart, position, ref scan);
        }

        Sweep(span, windowStart, position, scan.RawUntil, ref scan.SweptTo, ref scan.Line, ref scan.StringDepth, scan.Memo, scan.TokensFrom);
        return scan.Line != LineState.Tokens;
    }

    /// <summary>
    /// Determines whether <paramref name="position"/>, which the scan's sweep has passed, lies in a comment or a string between
    /// objects, as <see cref="IsHidden"/> does: from a sweep of its own (<see cref="ScanState.BehindTo"/>), which stands in
    /// tokens at the start of the position's line — past an end of line no backslash comes right before, as a string runs on
    /// over one after a backslash (<see cref="SweepLine"/>) —, and where the last object the scan took ends, or where the bytes
    /// it reads as they give them end, where later.
    /// </summary>
    /// <remarks>
    /// A sweep stands in tokens at each of those starts, whatever came before. Only a header whose tokens run across a
    /// position the sweep was taken to, past its own start, is judged so — across the comment that ends the line its number
    /// lies on, or a line that holds nothing but a comment after it: one header at most a line —, and its <c>obj</c> lies
    /// on a line that holds nothing but white space and the generation before it, which a walk reads by its tokens, so that
    /// no later header's walk crosses it: the positions judged so come in the order of the file. The sweep of its own takes
    /// up where it stopped for the one before, the line's start searched back no further than there
    /// (<see cref="LineStartBefore"/>), so that each byte is searched back once and swept once more at most, however far a
    /// line runs over ends of line a backslash comes right before (#358). It starts again where the last object the scan
    /// took ends, or the bytes it reads as they give them end, once those lie at or past where it stands; and, were a
    /// position to come before where it stands, from there too, the line searched back as far as it runs.
    /// </remarks>
    private bool IsHiddenOnItsLine(ReadOnlySpan<byte> span, long windowStart, long position, ref ScanState scan)
    {
        var floor = Math.Min(position, Math.Max(scan.TokensFrom, scan.RawUntil));

        if (scan.BehindTo <= floor || scan.BehindTo > position)
        {
            scan.BehindTo = floor;
            scan.BehindLine = LineState.Tokens;
            scan.BehindDepth = 0;
        }

        var lineStart = LineStartBefore(span, windowStart, position, scan.BehindTo);

        if (lineStart > scan.BehindTo)
        {
            scan.BehindTo = lineStart;
            scan.BehindLine = LineState.Tokens;
            scan.BehindDepth = 0;
        }

        Sweep(span, windowStart, position, 0, ref scan.BehindTo, ref scan.BehindLine, ref scan.BehindDepth, scan.Memo, scan.TokensFrom);
        return scan.BehindLine != LineState.Tokens;
    }

    /// <summary>
    /// Gives where the line that holds <paramref name="position"/> starts, no further back than <paramref name="floor"/>: past
    /// the last end of line before it that no backslash comes right before. The bytes are searched back from it, in the piece
    /// where it holds them, from the file otherwise, a read of <see cref="EndStreamSearchChunk"/> bytes at a time; a read the
    /// source gives short (#52) ends the search where it starts.
    /// </summary>
    private long LineStartBefore(ReadOnlySpan<byte> span, long windowStart, long position, long floor)
    {
        var end = position;

        while (end > floor)
        {
            // Each read holds the byte before it where the file does, which tells an end of line a backslash comes right
            // before.
            var start = Math.Max(floor, end - EndStreamSearchChunk);
            var from = Math.Max(0, start - 1);
            var held = from >= windowStart && end - windowStart <= span.Length;
            using var window = held ? PdfWindow.Empty : _source.GetWindow(from, (int)(end - from));
            var bytes = held ? span[(int)(from - windowStart)..(int)(end - windowStart)] : window.Memory.Span;

            if (bytes.Length < end - from)
            {
                return start;
            }

            var first = (int)(start - from);
            var index = bytes.Length;

            while (bytes[first..index].LastIndexOfAny((byte)'\r', (byte)'\n') is var found and >= 0)
            {
                index = first + found;

                if (index == 0 || bytes[index - 1] != (byte)'\\')
                {
                    return from + index + 1;
                }
            }

            end = start;
        }

        return floor;
    }

    /// <summary>
    /// Learns, for the memo's kinds alone, where a load ends the data of a stream whose indirect <c>/Length</c> names an
    /// object the file's bytes give (<see cref="TryReadLengthObject"/>), at the header or <c>trailer</c> keyword at
    /// <paramref name="position"/>, where they show that no <c>endstream</c> follows the length it holds
    /// (<see cref="EndDataWithLength"/>). At the first header or keyword past the data's start of the stream the scan last
    /// delimited (<see cref="ScanState.LengthObject"/>), within that data, the object is one of the last values the scan
    /// passed (<see cref="ScanState.Values"/>), the newest first, or else the header there. Finding neither there, the scan
    /// awaits it (<see cref="ScanState.PendingFrom"/>) at each header and keyword it meets after — the one where a stream
    /// after it reads its own length too —, past where the memo counts places as taken in data
    /// (<see cref="ScanState.KindUntil"/>), or in what it reads as that stream's data before the data of the first stream
    /// it meets there (<see cref="ScanState.PendingUntil"/>), and takes the first that gives it; a stream awaited in its
    /// turn — one whose data starts in the data of the stream awaited, in its place —, the data of an attached file met
    /// there (<see cref="ConfirmStream"/>), or the end of the file, ends the wait without it (<see cref="EndAwaitedData"/>).
    /// The data of an attached file (<see cref="StartsAttachedFile"/>), whose objects are its own, gives no length's object
    /// from inside it: its own is one of the last values, or one the scan awaits, either taken only where the bytes where
    /// its length ends the data show where the stream ends (<see cref="EndAttachedData"/>).
    /// </summary>
    /// <remarks>
    /// The object is read from the file's bytes alone, never through an index, so that a scan for the memo and a
    /// rebuild's do the same, whatever was read before; and what it gives changes nothing of what either takes
    /// (<see cref="ScanState.KindUntil"/>). It is read once at each header or keyword the scan meets while it awaits
    /// one, from the window the scan holds, and one stream is awaited at a time. One the scan never meets while it
    /// awaits it — lost with the <c>endstream</c>, more than <see cref="ScanState.ValueCount"/> values before the
    /// stream, or past a stream awaited in its turn —, or that holds anything but a non-negative integer, leaves the
    /// memo's kinds to turn where a load ends the data without a length, or, for an attached file's data, as they are.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EndDataAtLengthObject(ReadOnlySpan<byte> span, long windowStart, long position, ref ScanState scan)
    {
        // Only a scan for a memo reads a length's object, or awaits one (ConfirmStream).
        long length;

        if (scan.LengthObject >= 0)
        {
            var lengthObject = scan.LengthObject;
            var attached = scan.LengthAttached;
            scan.LengthObject = -1;

            // No object was passed since the stream: its data starts where the bytes are read anew.
            if (position < scan.KindUntil)
            {
                var dataStart = scan.TokensFrom;
                var found = TryReadLastValue(span, windowStart, lengthObject, ref scan, out length);

                if (!attached && (found || TryReadLengthObject(span, windowStart, position, lengthObject, out length)))
                {
                    EndDataWithLength(span, windowStart, dataStart, length, position, position, position, ref scan);
                }
                else if (!found || !EndAttachedData(span, windowStart, dataStart, length, position, after: false, ref scan))
                {
                    // The place was tried: the wait starts at the next one.
                    EndAwaitedData(span, windowStart, ref scan);
                    (scan.PendingObject, scan.PendingFrom, scan.PendingUntil, scan.PendingAttached, scan.PendingLineTo) = (lengthObject, dataStart, scan.KindUntil, attached, -1);
                    scan.Memo!.AwaitedFrom = dataStart;
                    return;
                }
            }
        }

        if (scan.PendingFrom >= 0 && (position < scan.PendingUntil || position >= scan.KindUntil) &&
            TryReadLengthObject(span, windowStart, position, scan.PendingObject, out length))
        {
            var dataStart = scan.PendingFrom;

            if (scan.PendingAttached)
            {
                if (EndAttachedData(span, windowStart, dataStart, length, position, after: true, ref scan))
                {
                    (scan.PendingFrom, scan.PendingObject, scan.PendingAttached) = (-1, -1, false);
                    scan.Memo!.AwaitedFrom = long.MaxValue;
                }

                return;
            }

            scan.PendingFrom = scan.PendingObject = -1;
            scan.Memo!.AwaitedFrom = long.MaxValue;
            EndDataWithLength(span, windowStart, dataStart, length, position, scan.PendingUntil, Math.Min(position, Math.Max(scan.PendingUntil, scan.PendingLineTo)), ref scan);
        }
    }

    /// <summary>
    /// Ends the wait for the length's object of the stream the scan awaits it for, if any
    /// (<see cref="ScanState.PendingFrom"/>), none of the headers and keywords it met giving it: the places the memo took
    /// from where a load ends the data of a stream whose length's object it cannot read, as far as the file's bytes tell
    /// (<see cref="DataEndWithoutEndStream"/>) — or, where sooner, from the first <c>xref</c> or <c>trailer</c> keyword the
    /// scan took past the data's start that starts its line (<see cref="FirstKeyword"/>) —, to where what the scan read as
    /// that data stops being
    /// that stream's (<see cref="ScanState.PendingUntil"/>) are held as taken between objects but where a comment or a
    /// string between objects holds them (<see cref="TakeCleanSwept"/>) — unless what it read so stops short of the end of
    /// the file with no <c>stream</c> keyword starting in it from that end, within <see cref="ScanChunkSize"/> bytes of
    /// there, a longer stretch not told (<see cref="StartsStreamWithin"/>): the data may hold an attached file's objects,
    /// which the memo then keeps as taken in it. The data of an attached file keeps its places so whatever the wait ends
    /// with. What the scan takes, it took as the bytes give it, whatever the wait ends with. Ended, the wait no longer
    /// keeps the memo whole only before the data's start (<see cref="ScanMemo.Builder.AwaitedFrom"/>).
    /// </summary>
    /// <remarks>
    /// A load ends the data at the next object the index places, where the scan, which reads no index, ends it at the next
    /// header: a section between the two — an update's table that the damage left between the data and that header — would
    /// be held as taken in the data. The keywords are those the scan took, the memo holding the <c>xref</c> ones and the scan's own
    /// list the <c>trailer</c> ones, and the bytes before each are read to tell whether it starts its line
    /// (<see cref="StartsLine"/>).
    /// </remarks>
    private void EndAwaitedData(ReadOnlySpan<byte> span, long windowStart, ref ScanState scan)
    {
        var dataStart = scan.PendingFrom;
        var attached = scan.PendingAttached;
        (scan.PendingFrom, scan.PendingObject, scan.PendingAttached) = (-1, -1, false);

        if (dataStart < 0)
        {
            return;
        }

        // Only a scan for a memo awaits a length's object. The wait ended, no length's object turns the places past the
        // data's start any more: the memo is no longer whole only before there.
        scan.Memo!.AwaitedFrom = long.MaxValue;

        if (attached || DataEndWithoutEndStream(dataStart, long.MaxValue, ref scan) is not (var end and >= 0))
        {
            return;
        }

        var from = FirstKeyword(scan.Memo!, scan.Trailers.Keywords, dataStart, Math.Min(end, scan.PendingUntil));

        if (from < scan.PendingUntil &&
            (scan.PendingUntil >= _source.Length || (end < scan.PendingUntil && StartsStreamWithin(span, windowStart, end, scan.PendingUntil))))
        {
            var to = Math.Max(scan.PendingUntil, scan.PendingLineTo);
            scan.Memo!.TakeRaw(scan.PendingUntil, to);
            TakeCleanSwept(span, windowStart, from, to, scan.Memo!, scan.TokensFrom);
        }
    }

    /// <summary>
    /// Gives where the first <c>xref</c> or <c>trailer</c> keyword the scan took at <paramref name="from"/> or past it and
    /// before <paramref name="to"/> starts that starts its line, as a section's keyword does (<see cref="StartsLine"/>), as
    /// <paramref name="memo"/> and <paramref name="trailers"/> hold them; <paramref name="to"/> where none does. The scan
    /// takes the word in the data of a stream it reads as the bytes give them, a string or a comment there holding it, which
    /// ends no data.
    /// </summary>
    /// <param name="memo">Holds the <c>xref</c> keywords.</param>
    /// <param name="trailers">Where the dictionary after each <c>trailer</c> keyword starts, right past it, in the order of the
    /// positions, as the scan meets them.</param>
    /// <param name="from">Where the stretch searched starts.</param>
    /// <param name="to">Where it ends.</param>
    private long FirstKeyword(ScanMemo.Builder memo, List<long> trailers, long from, long to)
    {
        var first = to;

        for (var at = memo.FirstXRefKeyword(from, to); at < to; at = memo.FirstXRefKeyword(at + 1, to))
        {
            if (StartsLine(at))
            {
                first = at;
                break;
            }
        }

        var index = trailers.BinarySearch(from + TrailerKeyword.Length);

        for (index = index < 0 ? ~index : index; index < trailers.Count && trailers[index] - TrailerKeyword.Length < first; index++)
        {
            if (StartsLine(trailers[index] - TrailerKeyword.Length))
            {
                return trailers[index] - TrailerKeyword.Length;
            }
        }

        return first;
    }

    /// <summary>
    /// Determines whether the keyword the scan took at <paramref name="position"/> starts its line: nothing but white space
    /// lies between the end of line before it, or the start of the file, and it, within the
    /// <see cref="PdfObjectParser.EndObjLookahead"/> bytes before it, read with the reads made for the memo's kinds
    /// (<see cref="_scanKindBytes"/>). False where those bytes hold no end of line, where the source gives them short, or
    /// once those reads have read as much as <see cref="MemoKindReadPasses"/> lets them: the keyword then ends no data.
    /// </summary>
    private bool StartsLine(long position)
    {
        if (_scanKindBytes >= MemoKindReadBound)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var start = Math.Max(0, position - bytes.Length);
        var wanted = (int)(position - start);
        var read = wanted == 0 ? 0 : _source.Fill(start, bytes[..wanted]);
        _scanKindBytes += read;

        if (read < wanted)
        {
            return false;
        }

        for (var at = read - 1; at >= 0; at--)
        {
            if (bytes[at] is (byte)'\r' or (byte)'\n')
            {
                return true;
            }

            if (!PdfCharacters.IsWhitespace(bytes[at]))
            {
                return false;
            }
        }

        return start == 0;
    }

    /// <summary>
    /// Determines whether the stream data that starts at <paramref name="dataStart"/> starts with a PDF or an FDF file's
    /// header, <c>%PDF-</c> or <c>%FDF-</c>, after the white space the first <see cref="PdfObjectParser.EndObjLookahead"/>
    /// bytes hold — from the window the scan holds where it holds them —: the data of an attached file, which holds objects
    /// of its own.
    /// </summary>
    /// <remarks>
    /// Those first bytes alone are read, as at a length's object, counted with neither the reads that confirm lengths nor
    /// those made for the memo's kinds: one read for each stream with an indirect <c>/Length</c>, and for each other stream
    /// the scan does not confirm, in a rebuild's scan as in a memo's (<see cref="ConfirmStream"/>) — none for a stream
    /// whose dictionary says <c>/Type /EmbeddedFile</c>, attached already —; and for each length's object a memo's scan
    /// meets awaiting an attached file's whose length ends the data, no <c>endstream</c> following, elsewhere than past an
    /// end-of-file marker (<see cref="EndAttachedData"/>).
    /// None for data that starts at the end of the file, which holds no header. A header after longer white space is not
    /// told, and the data is read as another stream's: the search for its length's object stops at the first header past
    /// its first <c>endstream</c>, and the memo counts its places as another stream's.
    /// </remarks>
    private bool StartsAttachedFile(ReadOnlySpan<byte> span, long windowStart, long dataStart)
    {
        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var wanted = (int)Math.Min(bytes.Length, _source.Length - dataStart);

        // A source may refuse a read of nothing (#167): data its stream keyword ends the file with is not read.
        if (wanted == 0)
        {
            return false;
        }

        ReadOnlySpan<byte> held = dataStart >= windowStart && dataStart - windowStart + wanted <= span.Length
            ? span.Slice((int)(dataStart - windowStart), wanted)
            : bytes[.._source.Fill(dataStart, bytes[..wanted])];
        var start = 0;

        while (start < held.Length && PdfCharacters.IsWhitespace(held[start]))
        {
            start++;
        }

        held = held[start..];
        return held.StartsWith("%PDF-"u8) || held.StartsWith("%FDF-"u8);
    }

    /// <summary>
    /// Gives where the data of the attached file that starts at <paramref name="dataStart"/>, whose length the scan could not
    /// confirm, ends as far as the file's bytes tell: at the first <c>endstream</c> at or past <paramref name="firstEnd"/>,
    /// the data's first, that an end-of-file marker precedes, white space alone between, as a file attached whole ends
    /// (<see cref="EndsWithEndOfFileMarker"/>); at its first <c>endstream</c> where none does, or at the end of the file
    /// where it has none. The bytes the scan holds are searched first, then the file, in reads that grow from
    /// <see cref="XRefWindow"/> to <see cref="ScanChunkSize"/>, each twice the one before.
    /// </summary>
    /// <remarks>
    /// The data of each attached file the scan meets starts past the last one's, so its first <c>endstream</c> lies at or past
    /// that one's: a search that starts within what the last read (<see cref="ScanState.AttachedSearchedTo"/>) takes its
    /// answer, the bytes there holding no other such <c>endstream</c>, and each byte of the file is so searched once a scan,
    /// however many attached files a file holds. An attached file that itself holds one written whole ends where that one
    /// does, and one whose end-of-file marker is lost — a file cut short — at its first <c>endstream</c>: what the scan takes
    /// past there is taken as the document's.
    /// </remarks>
    /// <param name="dataStart">Where the attached file's data starts.</param>
    /// <param name="firstEnd">Where the data's first <c>endstream</c> starts, or the file's length where none does.</param>
    /// <param name="span">The piece the scan holds.</param>
    /// <param name="windowStart">Where the piece starts in the file.</param>
    /// <param name="scan">Where the scan stands.</param>
    private long AttachedDataEnd(long dataStart, long firstEnd, ReadOnlySpan<byte> span, long windowStart, ref ScanState scan)
    {
        if (firstEnd <= scan.AttachedSearchedTo)
        {
            return scan.AttachedEnd >= firstEnd ? scan.AttachedEnd : firstEnd;
        }

        var position = firstEnd;

        if (position >= windowStart && position - windowStart < span.Length)
        {
            if (FindAttachedEnd(span, windowStart, dataStart, (int)(position - windowStart), ref scan))
            {
                return scan.AttachedEnd;
            }

            position = Math.Max(position, windowStart + span.Length - (StreamEnds.EndStreamKeyword.Length - 1));
        }

        var size = XRefWindow;

        while (position < _source.Length)
        {
            var asked = (int)Math.Min(size, _source.Length - position);
            using var window = _source.GetWindow(position, asked);

            if (FindAttachedEnd(window.Memory.Span, position, dataStart, 0, ref scan))
            {
                return scan.AttachedEnd;
            }

            if (window.Length < asked || position + window.Length >= _source.Length)
            {
                break;
            }

            position += window.Length - (StreamEnds.EndStreamKeyword.Length - 1);
            size = Math.Min(2 * size, ScanChunkSize);
        }

        scan.AttachedEnd = -1;
        scan.AttachedSearchedTo = _source.Length;
        return firstEnd;
    }

    /// <summary>
    /// Finds in <paramref name="bytes"/>, from <paramref name="from"/> on, the first <c>endstream</c> that ends the data of the
    /// attached file that starts at <paramref name="dataStart"/> (<see cref="AttachedDataEnd"/>), and records it in
    /// <paramref name="scan"/>.
    /// </summary>
    /// <param name="bytes">The bytes searched.</param>
    /// <param name="bytesStart">Where <paramref name="bytes"/> start in the file.</param>
    /// <param name="dataStart">Where the attached file's data starts.</param>
    /// <param name="from">Where the search starts in <paramref name="bytes"/>.</param>
    /// <param name="scan">Where the scan stands.</param>
    private bool FindAttachedEnd(ReadOnlySpan<byte> bytes, long bytesStart, long dataStart, int from, ref ScanState scan)
    {
        while (from < bytes.Length)
        {
            var found = bytes[from..].IndexOf(StreamEnds.EndStreamKeyword);

            if (found < 0)
            {
                return false;
            }

            var keyword = bytesStart + from + found;

            if (EndsWithEndOfFileMarker(bytes, bytesStart, dataStart, keyword))
            {
                scan.AttachedEnd = scan.AttachedSearchedTo = keyword;
                return true;
            }

            from += found + 1;
        }

        return false;
    }

    /// <summary>
    /// Gives where the scan passes the data of the attached file that starts at <paramref name="dataStart"/>
    /// (<see cref="StartsAttachedFile"/>), whose length it could not confirm, where the file's bytes say where that file
    /// ends: past the first <c>endstream</c>, from the data's first one on, that an end-of-file marker precedes, white space
    /// alone between (<see cref="AttachedDataEnd"/>), or, where that one is none of the attached file's, past the one its
    /// nesting gives (<see cref="NestedFileEnd"/>), where the <c>startxref</c> before that marker, read from the data's
    /// start, names a section of the attached file (<see cref="NamesOwnSection"/>), or where the nesting ends the data at
    /// an <c>endstream</c> no marker precedes, short of a stream's length, the attached file cut inside that stream; or,
    /// where the nesting runs the data to the end of the file and no direct length ends it within the file
    /// (<paramref name="unbounded"/>), at the end of the file, cut inside that data (<see cref="IsCutInAttachedFile"/>). -1
    /// where they do not say: the data is then read as the bytes give it (<see cref="ScanState.Passed"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// What the scan passes so is the attached file's, as the data of a stream whose length an <c>endstream</c> confirms
    /// is the stream's: none of its object headers is taken, and none of its trailers or cross-reference streams merged,
    /// so that a file cut inside an attached PDF serves its own objects and catalog, not the attached file's (#512). A scan
    /// for the memo passes it alike, so that a rebuild that replays the memo indexes what a rebuild's scan does.
    /// </para>
    /// <para>
    /// The marker alone does not end the data: the attached file may have lost its own end, and the first marker an
    /// <c>endstream</c> follows past there be a later attached file's, the document's objects lying between, or a file
    /// the attached file attaches in turn. A <c>startxref</c> that names a section of the file attached at
    /// <paramref name="dataStart"/> is that file's, which another file's, read from another start, names only by a
    /// coincidence. An attached file whose marker no <c>startxref</c> precedes within the bytes read, or whose
    /// <c>startxref</c> names no section — an FDF file, a file whose offsets a damage moved — has its data read as before.
    /// </para>
    /// <para>
    /// The reads are those of <see cref="AttachedDataEnd"/> and <see cref="NestedFileEnd"/>, the
    /// <see cref="PdfObjectParser.EndObjLookahead"/> bytes before the marker and at the section named, and the tail of the
    /// file once a scan; their bounds are not guards (ADR 34): past them, the data is read as before, a confirmation lost,
    /// never a wrong one.
    /// </para>
    /// </remarks>
    /// <param name="dataStart">Where the attached file's data starts.</param>
    /// <param name="unbounded">
    /// Whether no direct length ends the data within the file: an indirect one, none, or a direct one that runs past the
    /// file's end, or that ends the data where the file ends inside the <c>endstream</c> after it
    /// (<see cref="EndsFileInEndStream"/>). A direct length that ends the data short of there says where the stream ends,
    /// the object's end following it or not, and the file is not taken for cut inside the data.
    /// </param>
    /// <param name="span">The piece the scan holds.</param>
    /// <param name="windowStart">Where the piece starts in the file.</param>
    /// <param name="scan">Where the scan stands.</param>
    private long AttachedFileEnd(long dataStart, bool unbounded, ReadOnlySpan<byte> span, long windowStart, ref ScanState scan)
    {
        var held = dataStart >= windowStart && dataStart - windowStart < span.Length ? span[(int)(dataStart - windowStart)..] : [];
        var firstEnd = FindEndStream(dataStart, held, ref scan);
        var end = AttachedDataEnd(dataStart, firstEnd, span, windowStart, ref scan);

        if (scan.AttachedEnd >= firstEnd && NamesOwnSection(dataStart, end, span, windowStart))
        {
            return end + StreamEnds.EndStreamKeyword.Length;
        }

        Span<long> starts = stackalloc long[NestOpenStarts];
        end = NestedFileEnd(dataStart, span, windowStart, ref scan, starts, out var open, out var closedTo, out var marker);

        if (end >= 0)
        {
            return marker < 0 || NamesOwnSection(dataStart, marker + EndOfFileMarker.Length, span, windowStart) ? end + StreamEnds.EndStreamKeyword.Length : -1;
        }

        return end == NestUnended && unbounded && IsCutInAttachedFile(dataStart, starts[..open], closedTo, span, windowStart, ref scan) ? _source.Length : -1;
    }

    /// <summary>
    /// How many starts of the files the attached data attaches in turn, still open, <see cref="NestedFileEnd"/> keeps, the
    /// outermost first: those whose sections the file's last <c>startxref</c> may name where the file is cut inside them
    /// (<see cref="IsCutInAttachedFile"/>).
    /// </summary>
    /// <remarks>
    /// Not a guard (ADR 34): the starts are read only where the file is taken for cut inside an attached file, and a
    /// <c>startxref</c> of a file nested deeper than this, which none of the starts kept names, leaves the attached file's
    /// data read as the bytes give it (<see cref="AttachedFileEnd"/>); the scan then meets the files nested in it, the
    /// first whose own walk keeps that file's start holding the rest of the file, and what the files around it wrote
    /// before it is indexed as the document's. Only a file cut inside data nested nine deep reaches it.
    /// </remarks>
    private const int NestOpenStarts = 8;

    /// <summary><see cref="NestedFileEnd"/> where the data runs to the end of the file.</summary>
    private const long NestUnended = -1;

    /// <summary><see cref="NestedFileEnd"/> where a read the source gives short, or the reads' bound, ends the walk.</summary>
    private const long NestUntold = -2;

    /// <summary>
    /// <see cref="NestedFileEnd"/> where an object header or a stream lies short of the end of a stream of the data
    /// (<see cref="LosesStream"/>), or where the data's first <c>endstream</c> follows no object header.
    /// </summary>
    private const long NestLost = -3;

    /// <summary>
    /// How many bytes each read of <see cref="NestedFileEnd"/> holds past the last keyword it tries: those a keyword that
    /// starts there looks on to — a <c>stream</c> keyword, the white space and the file header past it, the byte past a
    /// keyword; the next read tries those that start past there.
    /// </summary>
    private const int NestLookAhead = 80;

    /// <summary>
    /// How many bytes before a <c>stream</c> keyword <see cref="AwaitedDataEnd"/> searches for its dictionary's
    /// <c>/Length</c>.
    /// </summary>
    private const int NestLengthLookBehind = 128;

    /// <summary>
    /// How many bytes of the read before each read of <see cref="NestedFileEnd"/> repeats, before those it tries first: those
    /// a keyword that starts there looks back on — the dictionary before a <c>stream</c> keyword
    /// (<see cref="NestLengthLookBehind"/>), the white space and the keyword before a file header, the byte before a keyword.
    /// </summary>
    private const int NestLookBehind = 256;

    /// <summary>
    /// Gives where the data of the attached file that starts at <paramref name="dataStart"/> ends as its nesting says: the
    /// first <c>endstream</c> that brings to 0 a count that starts at 1, that each data start of a file the data attaches in
    /// turn adds 1 to (<see cref="CountAttachedStarts"/>), and that each <c>endstream</c> takes 1 from that an end-of-file
    /// marker precedes since the <c>endstream</c> before it, or the data's start, no object header's <c>obj</c> between
    /// them (<see cref="HoldsObjToken"/>), whatever else lies between — a Ctrl-Z, junk, padding of any length —, as a file
    /// attached whole ends, or that comes short of the end a stream's direct length gives (<see cref="LosesStream"/>), the
    /// end of the data of a file cut inside that stream; <paramref name="marker"/> is where the last such marker starts, -1
    /// where none precedes that <c>endstream</c>. <see cref="NestLost"/> where an object header or a <c>stream</c> keyword
    /// comes short of that end: a file cut inside one of its streams, the bytes past there the document's or another
    /// file's, its data's end lost; and where the data's first <c>endstream</c>, no marker before it, follows no object
    /// header, as text that starts with a file header's bytes does, which holds no object an attached file could lend the
    /// document. <see cref="NestUnended"/> where none does up to the end of the file; <see cref="NestUntold"/> where a read the source
    /// gives short, or the reads the walks of a scan may make together (<see cref="ScanState.NestRead"/>, at most
    /// <see cref="LengthSearchReadPasses"/> readings of the file), end the walk.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The end of a file the attached file attaches whole, raw, is then none of its own, nor a marker the attached file's
    /// incremental update follows, nor a first-page trailer's: an object header follows those. The bytes come from the piece
    /// the scan holds where it holds a read whole, from the file otherwise, in reads that grow from <see cref="XRefWindow"/>
    /// to <see cref="ScanChunkSize"/>, each twice the one before, each repeating <see cref="NestLookBehind"/> bytes of the
    /// one before, so that where the reads end changes nothing. A walk reads from the data's start to its end; the data so
    /// ended is passed, and the next walk starts past it, but where the attached file's <c>startxref</c> names none of its
    /// sections, the data is read as the bytes give it, and the walk from a nested file's start reads again what the one
    /// before read: the reads' bound keeps a file of nested starts to a few readings of it. A read the source serves counts
    /// whole, one from the piece the scan holds as far as the walk tries it, so that the walks of a small file, whose reads
    /// that piece holds to the file's end, count the bytes they try, not that end. Not a guard (<see cref="AttachedFileEnd"/>).
    /// </para>
    /// <para>
    /// Where none ends the data, <paramref name="closedTo"/> tells where the last file the data attaches in turn ended, and
    /// <paramref name="starts"/> where those still open start, the outermost <paramref name="open"/> of them, at most as many
    /// as it holds (<see cref="NestOpenStarts"/>): what tells a nested file's <c>startxref</c> from the document's
    /// (<see cref="IsCutInAttachedFile"/>).
    /// </para>
    /// </remarks>
    /// <param name="dataStart">Where the attached file's data starts.</param>
    /// <param name="span">The piece the scan holds.</param>
    /// <param name="windowStart">Where the piece starts in the file.</param>
    /// <param name="scan">Where the scan stands.</param>
    /// <param name="starts">Where the files the data attaches in turn start, those still open, the outermost first.</param>
    /// <param name="open">How many of <paramref name="starts"/> are still open.</param>
    /// <param name="closedTo">Where the <c>endstream</c> that ended the last file the data attaches in turn lies, or -1.</param>
    /// <param name="marker">Where the end-of-file marker before the <c>endstream</c> found starts, or -1.</param>
    private long NestedFileEnd(long dataStart, ReadOnlySpan<byte> span, long windowStart, ref ScanState scan, Span<long> starts, out int open, out long closedTo, out long marker)
    {
        marker = -1;
        closedTo = -1;
        open = 0;
        var holdsHeader = false;
        var depth = 1L;
        var pending = -1L;
        var awaited = -1L;
        var first = true;
        var position = dataStart;
        var from = 0;
        var size = XRefWindow;

        while (scan.NestRead < LengthSearchReadBound)
        {
            var asked = (int)Math.Min(size, _source.Length - position);
            var held = position >= windowStart && position - windowStart + asked <= span.Length;
            using var window = held ? PdfWindow.Empty : _source.GetWindow(position, asked);
            var bytes = held ? span.Slice((int)(position - windowStart), asked) : window.Memory.Span;
            scan.NestRead += held ? 0 : bytes.Length;
            var last = position + asked >= _source.Length;

            if (bytes.Length < asked)
            {
                return NestUntold;
            }

            var done = last ? bytes.Length : bytes.Length - NestLookAhead;

            while (true)
            {
                var found = bytes[from..].IndexOf(StreamEnds.EndStreamKeyword);
                var ends = found >= 0 && from + found < done;
                var to = ends ? from + found : Math.Max(from, done);
                scan.NestRead += held ? (ends ? to + StreamEnds.EndStreamKeyword.Length : to) - from : 0;
                depth += CountAttachedStarts(bytes, position, from, to, starts, depth);

                if (LosesStream(bytes, position, from, to, ends, ref awaited, out var early))
                {
                    return NestLost;
                }

                var since = bytes[from..Math.Min(bytes.Length, to + EndOfFileMarker.Length - 1)].LastIndexOf(EndOfFileMarker);

                if (since >= 0 && from + since < to)
                {
                    pending = position + from + since;
                }

                var after = pending >= position ? (int)(pending - position) + EndOfFileMarker.Length : from;

                if (pending >= 0 && HoldsObjToken(bytes, after, to))
                {
                    pending = -1;
                }

                holdsHeader = holdsHeader || (first && HoldsObjToken(bytes, from, to));

                if (!ends)
                {
                    break;
                }

                if (pending >= 0 || early)
                {
                    if (--depth == 0)
                    {
                        marker = pending;
                        return position + to;
                    }

                    closedTo = position + to;
                }

                if (first && !holdsHeader && pending < 0)
                {
                    return NestLost;
                }

                pending = -1;
                first = false;
                from = to + StreamEnds.EndStreamKeyword.Length;
            }

            if (last)
            {
                open = (int)Math.Min(depth - 1, starts.Length);
                return NestUnended;
            }

            position += Math.Max(from, done) - NestLookBehind;
            from = NestLookBehind;
            size = Math.Min(2 * size, ScanChunkSize);
        }

        return NestUntold;
    }

    /// <summary>
    /// Determines whether, between <paramref name="from"/> and <paramref name="to"/> in <paramref name="bytes"/>, read from
    /// <paramref name="position"/>, an object header's <c>obj</c> or a <c>stream</c> keyword comes more than
    /// <see cref="PdfObjectParser.EndObjLookahead"/> bytes short of the end a stream of the attached data awaits, its direct
    /// length's (<paramref name="open"/>, -1 where none is awaited), which the data of a stream its writer wrote whole holds
    /// only by a coincidence; <paramref name="early"/> tells whether, where <paramref name="ends"/>, the <c>endstream</c> at
    /// <paramref name="to"/> does. Each <c>stream</c> keyword, a whole token, then awaits the end of its own data
    /// (<see cref="AwaitedDataEnd"/>), and an <c>endstream</c> ends what is awaited.
    /// </summary>
    private bool LosesStream(ReadOnlySpan<byte> bytes, long position, int from, int to, bool ends, ref long open, out bool early)
    {
        var at = from;
        early = false;

        while (true)
        {
            var keyword = FindToken(bytes, "stream"u8, at, to);
            var until = Math.Max(at, keyword < 0 ? to : keyword);
            var due = open - PdfObjectParser.EndObjLookahead;

            if (open >= 0 && ((keyword >= 0 && position + keyword < due) || HoldsObjToken(bytes, at, (int)Math.Clamp(due - position, at, until))))
            {
                return true;
            }

            if (keyword < 0)
            {
                early = ends && open >= 0 && position + to < due;
                break;
            }

            open = AwaitedDataEnd(bytes, position, keyword);
            at = keyword + "stream"u8.Length;
        }

        open = ends ? -1 : open;
        return false;
    }

    /// <summary>
    /// Gives where the data of the stream whose <c>stream</c> keyword starts at <paramref name="keyword"/> in
    /// <paramref name="bytes"/>, read from <paramref name="position"/>, ends as the direct <c>/Length</c> of its dictionary
    /// says, within the <see cref="NestLengthLookBehind"/> bytes before the keyword and past the last <c>obj</c> there, or
    /// -1: where it has none there, an indirect one, or where a file header follows the keyword, white space alone between,
    /// the data of a file attached in turn, whose own streams the walk tells.
    /// </summary>
    private long AwaitedDataEnd(ReadOnlySpan<byte> bytes, long position, int keyword)
    {
        var dataStart = keyword + "stream"u8.Length;
        dataStart += bytes[dataStart] == (byte)'\r' && dataStart + 1 < bytes.Length && bytes[dataStart + 1] == (byte)'\n' ? 2 : 1;
        var next = dataStart;

        while (next < bytes.Length && next - dataStart < PdfObjectParser.EndObjLookahead && PdfCharacters.IsWhitespace(bytes[next]))
        {
            next++;
        }

        if (bytes[next..].StartsWith("%PDF-"u8) || bytes[next..].StartsWith("%FDF-"u8))
        {
            return -1;
        }

        var dictionary = bytes[Math.Max(0, keyword - NestLengthLookBehind)..keyword];
        var lastObj = dictionary.LastIndexOf(ObjKeyword);
        dictionary = dictionary[(lastObj < 0 ? 0 : lastObj + ObjKeyword.Length)..];

        for (var end = dictionary.Length; dictionary[..end].LastIndexOf("/Length"u8) is var key and >= 0; end = key)
        {
            var keyEnd = key + "/Length"u8.Length;

            if (keyEnd < dictionary.Length && !PdfCharacters.IsRegular(dictionary[keyEnd]))
            {
                var lexer = new PdfLexer(dictionary, keyEnd);
                var length = lexer.Read();
                return length.Kind == PdfTokenKind.Integer && length.Integer >= 0 && lexer.Read().Kind != PdfTokenKind.Integer
                    ? position + dataStart + Math.Min(length.Integer, _source.Length)
                    : -1;
            }
        }

        return -1;
    }

    /// <summary>
    /// Counts the file headers <c>%PDF-</c> and <c>%FDF-</c> that start between <paramref name="from"/> and
    /// <paramref name="to"/> in <paramref name="bytes"/>, read from <paramref name="position"/>, where a <c>stream</c>
    /// keyword, a whole token, then white space alone within the <see cref="PdfObjectParser.EndObjLookahead"/> bytes before
    /// them, precede them, as an attached file's data starts (<see cref="StartsAttachedFile"/>): the keyword whose start or
    /// the byte before it <paramref name="bytes"/> do not hold is not told. Each start found is kept in
    /// <paramref name="starts"/> at the nesting <paramref name="depth"/> it opens, less 1, where it holds that many.
    /// </summary>
    private static int CountAttachedStarts(ReadOnlySpan<byte> bytes, long position, int from, int to, Span<long> starts, long depth)
    {
        var count = 0;

        // Both headers end with the same three bytes, which a vectorized search finds where a search for every percent sign
        // would stop at each byte of a comment's padding; the "DF-" of a header that starts before to ends by to + 4.
        var searched = bytes[..Math.Min(bytes.Length, to + 4)];

        for (var at = from + 2; at < searched.Length && searched[at..].IndexOf("DF-"u8) is var found and >= 0; at += found + 1)
        {
            var header = at + found - 2;

            if (header >= to)
            {
                break;
            }

            if (searched[header] != (byte)'%' || (searched[header + 1] != (byte)'P' && searched[header + 1] != (byte)'F'))
            {
                continue;
            }

            var keywordEnd = header;

            while (keywordEnd > 0 && header - keywordEnd < PdfObjectParser.EndObjLookahead && PdfCharacters.IsWhitespace(bytes[keywordEnd - 1]))
            {
                keywordEnd--;
            }

            var keyword = keywordEnd - "stream"u8.Length;

            if (keywordEnd < header && keyword > 0 && bytes[keyword..keywordEnd].SequenceEqual("stream"u8) && !PdfCharacters.IsRegular(bytes[keyword - 1]))
            {
                if (depth - 1 + count < starts.Length)
                {
                    starts[(int)(depth - 1 + count)] = position + header;
                }

                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Determines whether the file ends past <paramref name="dataEnd"/>, where a direct length ends a stream's data that no
    /// <c>endstream</c> follows, within the <see cref="PdfObjectParser.EndObjLookahead"/> bytes there, with nothing but white
    /// space and the start of that keyword: a file cut inside the stream's end, whose data is then all the file holds of it.
    /// </summary>
    private bool EndsFileInEndStream(long dataEnd)
    {
        var remaining = _source.Length - dataEnd;

        if (remaining is <= 0 or > PdfObjectParser.EndObjLookahead)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var held = bytes[.._source.Fill(dataEnd, bytes[..(int)remaining])];
        var start = 0;

        while (start < held.Length && PdfCharacters.IsWhitespace(held[start]))
        {
            start++;
        }

        return held.Length == remaining && held.Length - start < StreamEnds.EndStreamKeyword.Length && StreamEnds.EndStreamKeyword.StartsWith(held[start..]);
    }

    /// <summary>
    /// Determines whether the <c>startxref</c> before the last end-of-file marker within the
    /// <see cref="PdfObjectParser.EndObjLookahead"/> bytes before <paramref name="until"/>, an <c>endstream</c> that marker
    /// precedes with white space alone between (<see cref="AttachedDataEnd"/>) or that marker's end
    /// (<see cref="NestedFileEnd"/>), within those bytes, names, read from <paramref name="dataStart"/>, a section of the
    /// file attached there (<see cref="NamesAttachedSection"/>): the end of that file, not of another one. The bytes come
    /// from the piece the scan holds where it holds them, from the file otherwise.
    /// </summary>
    private bool NamesOwnSection(long dataStart, long until, ReadOnlySpan<byte> span, long windowStart)
    {
        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var start = Math.Max(dataStart, until - bytes.Length);
        var wanted = (int)(until - start);
        ReadOnlySpan<byte> held = start >= windowStart && start - windowStart + wanted <= span.Length
            ? span.Slice((int)(start - windowStart), wanted)
            : bytes[.._source.Fill(start, bytes[..wanted])];
        var marker = held.LastIndexOf(EndOfFileMarker);
        var keyword = held[..Math.Max(0, marker)].LastIndexOf(StartXRefKeyword);

        if (held.Length < wanted || keyword < 0 || (keyword > 0 && PdfCharacters.IsRegular(held[keyword - 1])))
        {
            return false;
        }

        // The marker, a comment to the lexer, and white space alone follow the offset.
        var lexer = new PdfLexer(held[..(marker + EndOfFileMarker.Length)], keyword + StartXRefKeyword.Length);
        var offset = lexer.Read();
        return offset.Kind == PdfTokenKind.Integer && lexer.Read().Kind == PdfTokenKind.EndOfInput &&
            NamesAttachedSection(dataStart, offset.Integer, start + keyword, span, windowStart);
    }

    /// <summary>
    /// Determines whether the file is cut inside the data of the attached file that starts at <paramref name="dataStart"/>,
    /// whose end its nesting does not give (<see cref="NestedFileEnd"/>): the last <c>startxref</c> of the file, within its
    /// last <see cref="TailSearchLength"/> bytes, the one a reader opens the file from, lies before that start, or there is
    /// none, or none an offset the end of the file does not cut follows, the document's own lost with the file's end; or it
    /// lies before <paramref name="closedTo"/>, where a file the data attaches in turn ended, a <c>startxref</c> of a file
    /// nested there; or it names a section of a file the data attaches in turn that is still open at the end of the file,
    /// read from where that file starts (<paramref name="starts"/>, the innermost tried first), or, where it names, read
    /// from the start of the file, no section of the document's, a section of the attached file
    /// (<see cref="NamesAttachedSection"/>): the file cut past that file's own <c>startxref</c>. The document's
    /// <c>startxref</c> names, read from an attached file's start, no section but by a coincidence: the document's end is
    /// the file's, and its objects past the attached data are its own.
    /// </summary>
    /// <remarks>
    /// A document's last <c>startxref</c> comes past the end of every file the data attaches in turn that the walk counted,
    /// and names a section the document wrote past its header: an offset of 0 names none of the document's. A file attached
    /// in turn that is still open at the end of the file is one the file is cut inside, or one whose end was lost too, and
    /// its sections are tried before the document's. The attached file's own data, which the walk did not end, is cut, or
    /// lost its end to a damage that leaves the document's end the file's: a <c>startxref</c> that names, read from the
    /// start of the file, a section of the document's is the document's, as a linearized document's last one names its
    /// first-page section at the offset where an attached file written alike has its own.
    /// </remarks>
    private bool IsCutInAttachedFile(long dataStart, ReadOnlySpan<long> starts, long closedTo, ReadOnlySpan<byte> span, long windowStart, ref ScanState scan)
    {
        if (scan.TailStartXRefAt == ScanState.TailUnread)
        {
            ReadTailStartXRef(ref scan);
        }

        var at = scan.TailStartXRefAt;
        var offset = scan.TailStartXRefOffset;

        if (at == ScanState.TailUntold)
        {
            return false;
        }

        if (at < dataStart || offset < 0 || at < closedTo)
        {
            return true;
        }

        for (var level = starts.Length - 1; level >= 0; level--)
        {
            if (NamesAttachedSection(starts[level], offset, at, span, windowStart))
            {
                return true;
            }
        }

        return !(offset > 0 && NamesAttachedSection(0, offset, dataStart, span, windowStart)) && NamesAttachedSection(dataStart, offset, at, span, windowStart);
    }

    /// <summary>
    /// Determines whether <paramref name="bytes"/> hold an <c>obj</c> keyword that starts at <paramref name="from"/> or past it
    /// and before <paramref name="to"/>, a whole token, as an object header's is, not the end of an <c>endobj</c>
    /// (<see cref="FindToken"/>).
    /// </summary>
    private static bool HoldsObjToken(ReadOnlySpan<byte> bytes, int from, int to) => FindToken(bytes, ObjKeyword, from, to) >= 0;

    /// <summary>
    /// Gives where the first <paramref name="keyword"/> that starts at <paramref name="from"/> or past it and before
    /// <paramref name="to"/> in <paramref name="bytes"/>, a whole token, starts, or -1: no regular byte before it, the
    /// bytes' first aside, and one that is not after it — which one the bytes end with lacks.
    /// </summary>
    private static int FindToken(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> keyword, int from, int to)
    {
        var searched = bytes[..Math.Min(bytes.Length, to + keyword.Length - 1)];

        for (; from < to && searched[from..].IndexOf(keyword) is var found and >= 0; from += found + 1)
        {
            var at = from + found;
            var end = at + keyword.Length;

            if ((at == 0 || !PdfCharacters.IsRegular(bytes[at - 1])) && end < bytes.Length && !PdfCharacters.IsRegular(bytes[end]))
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>
    /// Reads, once a scan, where the last <c>startxref</c> of the file lies within its last <see cref="TailSearchLength"/>
    /// bytes and the offset that follows it (<see cref="ScanState.TailStartXRefAt"/>), as a reader opening the file finds
    /// it, from the file's bytes alone; a window the source gives shorter than asked leaves it untold.
    /// </summary>
    private void ReadTailStartXRef(ref ScanState scan)
    {
        var length = (int)Math.Min(TailSearchLength, _source.Length);
        var start = _source.Length - length;
        using var window = _source.GetWindow(start, length);
        var span = window.Memory.Span;
        var index = span.LastIndexOf(StartXRefKeyword);
        scan.TailStartXRefOffset = -1;

        if (span.Length < length)
        {
            scan.TailStartXRefAt = ScanState.TailUntold;
            return;
        }

        scan.TailStartXRefAt = index < 0 ? -1 : start + index;

        if (index >= 0)
        {
            var offset = new PdfLexer(span, index + StartXRefKeyword.Length).Read();
            // An offset the end of the file cuts — its digits run to it — is no offset the file's reader can take either.
            scan.TailStartXRefOffset = offset.Kind == PdfTokenKind.Integer && offset.Integer >= 0 && offset.End < span.Length ? offset.Integer : -1;
        }
    }

    /// <summary>
    /// Determines whether <paramref name="offset"/>, read from <paramref name="dataStart"/> as the offsets of the file that
    /// starts there are — an attached file's, or the document's from 0 —, names a cross-reference section of that file
    /// before its <c>startxref</c> at <paramref name="before"/>: an <c>xref</c> keyword, or the header of a cross-reference
    /// stream, within the <see cref="PdfObjectParser.EndObjLookahead"/> bytes there, from the piece the scan holds where it
    /// holds them, from the file otherwise. An offset of 0 names the
    /// file's header, as a linearized file's first-page trailer writes it: the first-page section that follows the file's
    /// linearization dictionary, where its first object is one, and no section otherwise.
    /// </summary>
    private bool NamesAttachedSection(long dataStart, long offset, long before, ReadOnlySpan<byte> span, long windowStart)
    {
        if (offset < 0 || offset >= before - dataStart)
        {
            return false;
        }

        var position = dataStart + offset;
        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var wanted = (int)Math.Min(bytes.Length, _source.Length - position);
        ReadOnlySpan<byte> held = position >= windowStart && position - windowStart + wanted <= span.Length
            ? span.Slice((int)(position - windowStart), wanted)
            : bytes[.._source.Fill(position, bytes[..wanted])];
        var lexer = new PdfLexer(held);
        var first = lexer.Read();

        if (first.IsKeyword(XRefKeyword))
        {
            return true;
        }

        var generation = lexer.Read();

        if (first.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer || !lexer.Read().IsKeyword(ObjKeyword))
        {
            return false;
        }

        // Read from another file's start, a first-page trailer's 0 names that file's header, which an object follows too.
        var opening = lexer.Read().Kind;
        var key = lexer.Read();
        return offset > 0 || (opening == PdfTokenKind.DictionaryStart && key.Kind == PdfTokenKind.Name && key.Text.SequenceEqual("Linearized"u8));
    }

    /// <summary>
    /// Holds as taken between objects what the scan takes past where a load with <paramref name="length"/> ends the data
    /// that starts at <paramref name="dataStart"/>, where the bytes show that no <c>endstream</c> follows that length, a
    /// length past the end of the file too (<see cref="DataEndWithoutEndStream"/>): the places the memo took from that end
    /// to <paramref name="revisedTo"/> (<see cref="TakeCleanSwept"/>) — those from <paramref name="rawFrom"/> on, past the
    /// data's first <c>endstream</c> on its line, which it took as between objects, held as taken in the data first, for
    /// that sweep to tell (<see cref="ScanState.PendingLineTo"/>) —, and, where the scan still reads that data at
    /// <paramref name="position"/>, or meets there the length's object it awaited past the data's first <c>endstream</c> on
    /// its line (<see cref="IsOnAwaitedRawLine"/>), those it takes from that end on, up to where it next reads data as the
    /// bytes give them (<see cref="ScanState.KindUntil"/>, which that end lowers and never raises), that object's header
    /// among them — but, either way, a place a comment or a
    /// string between objects holds there, swept from that end as a scan between objects sweeps the bytes, which stays
    /// held as taken in the data (<see cref="KindAt"/>). The scan itself reads on as
    /// before, the data as the bytes give it up to its first <c>endstream</c>: read from the file's bytes, the length may
    /// be no length of the stream's — the last values the scan passed may hold an older revision's object of its number,
    /// or an attached file's, and the data a header of that number, an attached file's —, and a scan that ended the data
    /// there would read the rest of it between objects, where a comment or a string in it would hide the header of the
    /// object after it. An <c>endstream</c> after the length, first bytes past it that do not tell — white space or
    /// comments that run past them among them (<see cref="SignificantPastLength"/>) —, or the reads made for the memo's
    /// kinds at their bound (<see cref="MemoKindReadPasses"/>), leaves the kinds as they are; and so does, where the scan
    /// still reads that data at <paramref name="position"/>, a first <c>endstream</c> of the data that ends the stream as far as the bytes tell — an
    /// <c>endobj</c> follows it (<see cref="IsEndObjAt"/>), and no <c>stream</c> keyword starts between
    /// <paramref name="position"/> and it, within <see cref="ScanChunkSize"/> bytes of there, a longer stretch not told
    /// (<see cref="StartsStreamWithin"/>) —: the data may hold an attached file's objects, which the memo then
    /// holds as taken in it.
    /// </summary>
    /// <remarks>
    /// A rebuild's scan, which keeps no kind, reads no length's object for them, and never comes here
    /// (<see cref="ConfirmStream"/>).
    /// </remarks>
    private void EndDataWithLength(
        ReadOnlySpan<byte> span, long windowStart, long dataStart, long length, long position, long rawFrom, long revisedTo, ref ScanState scan)
    {
        var declaredEnd = DeclaredEnd(dataStart, length);
        var next = SignificantPastLength(span, windowStart, declaredEnd);

        if (next < 0 ||
            DataEndWithoutEndStream(dataStart, declaredEnd, ref scan) is not (var end and >= 0) ||
            (position < scan.KindUntil && scan.KindUntil < _source.Length && !StartsStreamWithin(span, windowStart, position, scan.KindUntil) &&
             IsEndObjAt(scan.KindUntil + StreamEnds.EndStreamKeyword.Length, ref _scanKindBytes, MemoKindReadBound)))
        {
            return;
        }

        scan.Memo!.TakeRaw(Math.Max(rawFrom, end), revisedTo);
        TakeCleanSwept(span, windowStart, end, revisedTo, scan.Memo, scan.TokensFrom);

        // As where the scan passes a stream: that end lies past the data's first endstream only where a source reads short.
        // An awaited length's object on that endstream's line leaves what follows it there to the sweep from that end.
        if (position < scan.KindUntil || IsOnAwaitedRawLine(span, windowStart, position, ref scan))
        {
            LowerKindUntil(end, ref scan);
        }
    }

    /// <summary>
    /// Learns, for the memo's kinds alone, where the data of an attached file that starts at <paramref name="dataStart"/>
    /// ends (<see cref="StartsAttachedFile"/>), from <paramref name="length"/>, read in the file's bytes at the object its
    /// indirect <c>/Length</c> names, only where the bytes where that length ends the data end the stream: an
    /// <c>endstream</c>, the data intact, every place the memo took within it held as taken there — those past its first
    /// <c>endstream</c>, which the scan's own sweep told, too (<see cref="ScanMemo.Builder.TakeRaw"/>) —, and those the scan
    /// takes in it after held so; or the end of the stream's object, the <c>endstream</c> lost (<see cref="EndsObjectAt"/>),
    /// the places within the data held so as well, and those past it held as taken between objects, as past where a load
    /// ends a stream's data (<see cref="EndDataWithLength"/>) — an awaited length's those the scan noted past the data's
    /// first <c>endstream</c> on its line too (<see cref="ScanState.PendingLineTo"/>). Either way, the memo counts places as
    /// taken in the data up to that end at least (<see cref="ScanState.KindUntil"/>, raised to there wherever the scan
    /// stands), and, past the <c>endstream</c> lost, up to there alone where the scan still reads the data, or meets an
    /// awaited length's object past the data's first <c>endstream</c> on its line. A length's object met past the data's start
    /// (<paramref name="after"/>), which the scan awaited, is taken only where it lies past where its length ends the data,
    /// and, the <c>endstream</c> lost, for data that starts with a file's header, which holds objects of its own, an
    /// <c>endobj</c> or a header following each, only where the data ends there as such a file does, with an end-of-file
    /// marker and white space (<see cref="EndsWithEndOfFileMarker"/>): any other is taken for the attached file's own object
    /// of its stream's length's number (#392). An <c>endstream</c> there takes it whatever the data ends with, as a file
    /// attached whole may end with bytes or long padding past its marker. False where the length is not taken.
    /// </summary>
    /// <remarks>
    /// The bytes where the length ends the data are read once, a first read as past a length (<see cref="SignificantPastLength"/>),
    /// and an <c>endobj</c> behind white space longer than it read on with the reads made for the memo's kinds
    /// (<see cref="IsEndObjAt"/>); for an awaited length no <c>endstream</c> follows, the bytes before that end, and the
    /// data's first bytes again where those end otherwise than an attached file does.
    /// </remarks>
    private bool EndAttachedData(ReadOnlySpan<byte> span, long windowStart, long dataStart, long length, long position, bool after, ref ScanState scan)
    {
        var declaredEnd = DeclaredEnd(dataStart, length);

        if (declaredEnd >= _source.Length || (after && position < declaredEnd))
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var wanted = (int)Math.Min(bytes.Length, _source.Length - declaredEnd);
        ReadOnlySpan<byte> held = declaredEnd >= windowStart && declaredEnd - windowStart + wanted <= span.Length
            ? span.Slice((int)(declaredEnd - windowStart), wanted)
            : bytes[.._source.Fill(declaredEnd, bytes[..wanted])];

        if (StreamEnds.ReadEnd(held, declaredEnd + held.Length >= _source.Length).Kind == StreamEndKind.EndStream)
        {
            scan.Memo!.TakeRaw(dataStart, declaredEnd);
            RaiseKindUntil(declaredEnd, ref scan);
            return true;
        }

        // An endobj or a header follows an attached file's own objects too: with the endstream lost, only the end-of-file
        // marker the file ends with tells its stream's length from its own object of that number.
        if ((after && !EndsWithEndOfFileMarker(span, windowStart, dataStart, declaredEnd) && StartsAttachedFile(span, windowStart, dataStart)) ||
            !EndsObjectAt(span, windowStart, declaredEnd))
        {
            return false;
        }

        // An awaited length revises, with the places in the data, those the scan noted on the line of its first endstream.
        var rawFrom = after ? scan.PendingUntil : position;
        var revisedTo = after ? Math.Min(position, Math.Max(scan.PendingUntil, scan.PendingLineTo)) : position;
        scan.Memo!.TakeRaw(dataStart, declaredEnd);
        scan.Memo.TakeRaw(Math.Max(rawFrom, declaredEnd), revisedTo);
        TakeCleanSwept(span, windowStart, declaredEnd, revisedTo, scan.Memo, scan.TokensFrom);
        RaiseKindUntil(declaredEnd, ref scan);

        if (position < scan.KindUntil || (after && IsOnAwaitedRawLine(span, windowStart, position, ref scan)))
        {
            LowerKindUntil(declaredEnd, ref scan);
        }

        return true;
    }

    /// <summary>
    /// Determines whether the data that starts at <paramref name="dataStart"/> ends, before <paramref name="declaredEnd"/>,
    /// with an end-of-file marker <c>%%EOF</c> and white space alone after it, within the
    /// <see cref="PdfObjectParser.EndObjLookahead"/> bytes before there — from the window the scan holds where it holds
    /// them —, as a file attached whole ends; false where those bytes, or a read the source gives short of them, end
    /// otherwise.
    /// </summary>
    private bool EndsWithEndOfFileMarker(ReadOnlySpan<byte> span, long windowStart, long dataStart, long declaredEnd)
    {
        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var start = Math.Max(dataStart, declaredEnd - bytes.Length);
        var wanted = (int)(declaredEnd - start);

        // Data too short to hold the marker is not read: a source may refuse a read of nothing (#167).
        if (wanted < EndOfFileMarker.Length)
        {
            return false;
        }

        ReadOnlySpan<byte> held = start >= windowStart && start - windowStart + wanted <= span.Length
            ? span.Slice((int)(start - windowStart), wanted)
            : bytes[.._source.Fill(start, bytes[..wanted])];

        if (held.Length < wanted)
        {
            return false;
        }

        var end = held.Length;

        while (end > 0 && PdfCharacters.IsWhitespace(held[end - 1]))
        {
            end--;
        }

        return held[..end].EndsWith(EndOfFileMarker);
    }

    /// <summary>
    /// Determines whether <paramref name="position"/>, where the scan meets the length's object of the stream it awaits it
    /// for (<see cref="ScanState.PendingFrom"/>), lies past that data's first <c>endstream</c> on its line
    /// (<see cref="IsOnRawLine"/>), that <c>endstream</c> where the scan stops reading the data as the bytes give them
    /// (<see cref="ScanState.RawUntil"/>): the places the scan takes after it on that line are then told by the sweep from
    /// where that length ends the data (<see cref="KindAt"/>).
    /// </summary>
    private bool IsOnAwaitedRawLine(ReadOnlySpan<byte> span, long windowStart, long position, ref ScanState scan) =>
        scan.PendingUntil == scan.RawUntil && position >= scan.RawUntil && IsOnRawLine(span, windowStart, position, ref scan);

    /// <summary>
    /// Determines whether the bytes at <paramref name="declaredEnd"/>, where a length ends an attached file's data, end the
    /// stream's object, its <c>endstream</c> lost: an <c>endobj</c> follows (<see cref="IsEndObjAt"/>), or, the
    /// <c>endobj</c> lost too, the next object's header, after white space and comments, within the first
    /// <see cref="PdfObjectParser.EndObjLookahead"/> bytes — from the window the scan holds where it holds them —, as a load
    /// with that length ends the data where the next header follows it (<see cref="DataEndWithoutEndStream"/>).
    /// </summary>
    private bool EndsObjectAt(ReadOnlySpan<byte> span, long windowStart, long declaredEnd)
    {
        if (declaredEnd >= _source.Length)
        {
            return false;
        }

        if (IsEndObjAt(declaredEnd, ref _scanKindBytes, MemoKindReadBound))
        {
            return true;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var wanted = (int)Math.Min(bytes.Length, _source.Length - declaredEnd);
        ReadOnlySpan<byte> held = declaredEnd >= windowStart && declaredEnd - windowStart + wanted <= span.Length
            ? span.Slice((int)(declaredEnd - windowStart), wanted)
            : bytes[.._source.Fill(declaredEnd, bytes[..wanted])];
        var lexer = new PdfLexer(held, StreamEnds.SkipGap(held, 0));
        var number = lexer.Read();
        var generation = lexer.Read();
        var keyword = lexer.Read();
        return number.Kind == PdfTokenKind.Integer && generation.Kind == PdfTokenKind.Integer && keyword.IsKeyword("obj"u8) &&
            (keyword.End < held.Length || declaredEnd + held.Length >= _source.Length);
    }

    /// <summary>
    /// Lowers where the memo stops counting places as taken in the data (<see cref="ScanState.KindUntil"/>) to
    /// <paramref name="end"/>, where a load ends a stream's data, the sweeps for the memo's kinds starting again from there.
    /// </summary>
    private static void LowerKindUntil(long end, ref ScanState scan)
    {
        if (end < scan.KindUntil)
        {
            scan.KindUntil = end;
            scan.KindSweptTo = scan.KindAheadTo = -1;
        }
    }

    /// <summary>
    /// Raises where the memo stops counting places as taken in the data (<see cref="ScanState.KindUntil"/>) to
    /// <paramref name="end"/>, where a load ends an attached file's data, wherever the scan stands: the places it takes
    /// before there are the attached file's, and the sweeps for the memo's kinds start again from there.
    /// </summary>
    private static void RaiseKindUntil(long end, ref ScanState scan)
    {
        if (end > scan.KindUntil)
        {
            scan.KindUntil = end;
            scan.KindSweptTo = scan.KindAheadTo = -1;
        }
    }

    /// <summary>
    /// Gives where a declared length ends a stream's data that starts at <paramref name="dataStart"/>: past the end of the
    /// file for a length that runs past it, which no <c>endstream</c> follows — a byte past it, or, for a source that says
    /// it holds as many bytes as a position can name, that last position, which no sum overflows.
    /// </summary>
    /// <param name="dataStart">Where the data starts in the file.</param>
    /// <param name="length">The declared length; a negative one gives a position before the data's start.</param>
    private long DeclaredEnd(long dataStart, long length) =>
        length <= _source.Length - dataStart ? dataStart + length : _source.Length < long.MaxValue ? _source.Length + 1 : long.MaxValue;

    /// <summary>
    /// Gives where the first byte at or past <paramref name="declaredEnd"/>, where a length the scan read from the file's
    /// bytes ends a stream's data, lies that is neither white space nor part of a comment, a comment only after white space
    /// (<see cref="StreamEnds.SkipGap"/>), where the <see cref="PdfObjectParser.EndObjLookahead"/> bytes there show that no
    /// <c>endstream</c> starts at it — from the window the scan holds where it holds them —; the length of the file where
    /// the file ends first, a declared end past it too; -1 where an <c>endstream</c> starts there, or where those bytes do
    /// not tell: white space or comments that run past them, or past a read the source gives short, a keyword they cut.
    /// </summary>
    /// <remarks>
    /// Those first bytes alone are read, and not counted with the reads made for the memo's kinds
    /// (<see cref="_scanKindBytes"/>), as at a length's object: that length may be no length of the stream's — a valid
    /// file's stream may hold, in its data, an object of its length's number, an attached file's —, and may end the data
    /// anywhere in the file, many streams' data in one run of white space, which reading on would cross once for each.
    /// </remarks>
    private long SignificantPastLength(ReadOnlySpan<byte> span, long windowStart, long declaredEnd)
    {
        if (declaredEnd >= _source.Length)
        {
            return _source.Length;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var wanted = (int)Math.Min(bytes.Length, _source.Length - declaredEnd);
        ReadOnlySpan<byte> held = declaredEnd >= windowStart && declaredEnd - windowStart + wanted <= span.Length
            ? span.Slice((int)(declaredEnd - windowStart), wanted)
            : bytes[.._source.Fill(declaredEnd, bytes[..wanted])];
        return StreamEnds.ReadEnd(held, declaredEnd + held.Length >= _source.Length).Kind == StreamEndKind.None
            ? declaredEnd + StreamEnds.SkipGap(held, 0)
            : -1;
    }

    /// <summary>
    /// Reads the object an indirect <c>/Length</c> names (<paramref name="lengthObject"/>) at one of the last values the scan
    /// passed (<see cref="ScanState.Values"/>), the newest first, as <see cref="TryReadLengthObject"/> does: the first that
    /// is that object and holds a length. None the scan passed before the last <c>trailer</c> keyword it noted or the last
    /// cross-reference stream it passed (<see cref="ScanState.ValuesFloor"/>), each of which ends a revision: those are an
    /// older revision's, whose stream of that length a later revision may have rewritten, and a length one gives may end the
    /// rewritten stream's data at another stream's <c>endstream</c>.
    /// </summary>
    private bool TryReadLastValue(ReadOnlySpan<byte> span, long windowStart, long lengthObject, ref ScanState scan, out long length)
    {
        length = -1;

        for (var back = 1; back <= ScanState.ValueCount && back <= scan.ValuesPassed - scan.ValuesFloor; back++)
        {
            if (TryReadLengthObject(span, windowStart, scan.Values[(int)((scan.ValuesPassed - back) & (ScanState.ValueCount - 1))], lengthObject, out length))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a <c>stream</c> keyword, a whole token, starts at <paramref name="from"/> or past it and before
    /// <paramref name="to"/> — the stream of another object, whose <c>endstream</c> the data's first one may be —,
    /// searching the <see cref="ScanChunkSize"/> bytes at most from the byte before <paramref name="from"/>. They are
    /// searched up to the first keyword that answers: those the scan holds (<paramref name="span"/>) as they are, then the
    /// file's, in reads that grow from <see cref="PdfObjectParser.EndObjLookahead"/> to <see cref="EndStreamSearchChunk"/>
    /// bytes, each twice the one before, counted with the reads made for the memo's kinds (<see cref="_scanKindBytes"/>).
    /// False where the bytes searched hold no keyword starting before <paramref name="to"/> — a stretch that runs past them
    /// is not told —, where the source gives a read shorter than asked, or where those reads have read as much as they
    /// may: the data may then be held as an intact stream's, an attached file's whose length's object the scan never meets
    /// among them, the places the memo took in it kept as taken there (<see cref="EndDataWithLength"/>,
    /// <see cref="EndAwaitedData"/>). Only the memo's kinds hang on the answer: what the scan takes does not.
    /// </summary>
    private bool StartsStreamWithin(ReadOnlySpan<byte> span, long windowStart, long from, long to)
    {
        var start = Math.Max(0, from - 1);
        var end = start + Math.Min(ScanChunkSize, Math.Min(_source.Length, to + "stream"u8.Length) - start);
        var held = start >= windowStart && start - windowStart < span.Length ? span[(int)(start - windowStart)..] : [];
        held = held[..(int)Math.Min(held.Length, end - start)];

        if (HoldsStreamKeyword(held, start, from, to))
        {
            return true;
        }

        var position = start + held.Length;

        for (var size = PdfObjectParser.EndObjLookahead; position < end; size = Math.Min(2 * size, EndStreamSearchChunk))
        {
            if (_scanKindBytes >= MemoKindReadBound)
            {
                return false;
            }

            // Each read repeats a keyword the bytes before it cut, with the byte before it and the one after.
            var pieceStart = Math.Max(start, position - ("stream"u8.Length + 1));
            var asked = (int)Math.Min(size, end - pieceStart);
            using var window = _source.GetWindow(pieceStart, asked);
            _scanKindBytes += window.Length;

            if (HoldsStreamKeyword(window.Memory.Span, pieceStart, from, to))
            {
                return true;
            }

            if (window.Length < asked)
            {
                return false;
            }

            position = pieceStart + asked;
        }

        return false;
    }

    /// <summary>
    /// Determines whether <paramref name="piece"/>, the file's bytes from <paramref name="pieceStart"/>, holds a
    /// <c>stream</c> keyword that starts at <paramref name="from"/> or past it and before <paramref name="to"/>, a whole
    /// token: one that ends the piece is whole only where the file ends with it, and one the piece starts with is not told.
    /// </summary>
    private bool HoldsStreamKeyword(ReadOnlySpan<byte> piece, long pieceStart, long from, long to)
    {
        var keyword = "stream"u8;

        for (var at = 0; at < piece.Length; at++)
        {
            var found = piece[at..].IndexOf(keyword);

            if (found < 0)
            {
                break;
            }

            at += found;
            var end = at + keyword.Length;

            if (pieceStart + at >= from && pieceStart + at < to && at > 0 && !PdfCharacters.IsRegular(piece[at - 1]) &&
                (end < piece.Length ? !PdfCharacters.IsRegular(piece[end]) : pieceStart + end >= _source.Length))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether <paramref name="position"/>, past the data of a stream whose length the scan could not confirm,
    /// lies in a comment or a string between objects, as <see cref="IsHidden"/> does, with a sweep of its own that runs
    /// ahead of the scan's own sweep and leaves it where it stood.
    /// </summary>
    /// <remarks>
    /// The scan's sweep moves forward only, and a header is told by where it stands once swept to the header's start: swept
    /// past a keyword that lies in a comment between a header's tokens, it would tell that header otherwise. The sweep ahead
    /// starts where the scan's own stands whenever that one has caught up with it or been moved past it, and from where it
    /// stopped otherwise, so that each sweep crosses a byte once at most. The scan's own sweep does not take up where the
    /// sweep ahead stopped: it sweeps as it did before the scan looked for <c>xref</c> keywords, with no test of the sweep
    /// ahead for each header.
    /// </remarks>
    private bool IsHiddenAhead(ReadOnlySpan<byte> span, long windowStart, long position, ref ScanState scan)
    {
        if (scan.AheadTo <= scan.SweptTo)
        {
            scan.AheadTo = scan.SweptTo;
            scan.AheadLine = scan.Line;
            scan.AheadDepth = scan.StringDepth;
        }

        Sweep(span, windowStart, position, scan.RawUntil, ref scan.AheadTo, ref scan.AheadLine, ref scan.AheadDepth, scan.Memo, scan.TokensFrom);
        return scan.AheadLine != LineState.Tokens;
    }

    /// <summary>
    /// Gives how the memo holds the place the scan takes at <paramref name="at"/> (<see cref="ScannedPlaceKind"/>): as taken
    /// in the data before <see cref="ScanState.KindUntil"/>; past <see cref="ScanState.RawUntil"/>, where the scan's own
    /// sweep told it, as taken between objects; between the two — past where a load ends the data of a stream whose length
    /// the scan cannot confirm, in what the scan still reads as the bytes give them —, and on the line that holds
    /// <see cref="ScanState.RawUntil"/> past such an end (<see cref="IsOnRawLine"/>), as taken between objects only where a
    /// sweep of its own from where that load ends the data shows no comment nor string between objects there holding it
    /// (<see cref="SweepForKind"/>), as a scan between objects would take it. While the scan awaits the length's object of
    /// a stream, an attached file's too, that end not known yet, a place on that line is noted, for that sweep to tell once
    /// the scan learns it (<see cref="ScanState.PendingLineTo"/>).
    /// </summary>
    /// <param name="span">The window the scan holds.</param>
    /// <param name="windowStart">Where the window starts in the file.</param>
    /// <param name="at">Where the place starts in the file.</param>
    /// <param name="scan">Where the scan stands.</param>
    /// <param name="ahead">Whether the place is an <c>xref</c> keyword, told by a sweep ahead, as <see cref="IsHiddenAhead"/>
    /// tells one.</param>
    private ScannedPlaceKind KindAt(ReadOnlySpan<byte> span, long windowStart, long at, ref ScanState scan, bool ahead)
    {
        if (at < scan.KindUntil)
        {
            return ScannedPlaceKind.Raw;
        }

        if (at < scan.RawUntil || (scan.KindUntil < scan.RawUntil && IsOnRawLine(span, windowStart, at, ref scan)))
        {
            return SweepForKind(span, windowStart, at, ref scan, ahead);
        }

        if (scan.PendingFrom >= 0 && scan.PendingUntil == scan.RawUntil && IsOnRawLine(span, windowStart, at, ref scan))
        {
            scan.PendingLineTo = at + 1;
        }

        return ScannedPlaceKind.Clean;
    }

    /// <summary>
    /// Determines whether <paramref name="at"/>, past where the scan stops reading a stream's data as the bytes give it
    /// (<see cref="ScanState.RawUntil"/>), lies on the line that holds that end, no end of line between but one right after a
    /// backslash — in a string or not, as a string runs on over one (<see cref="SweepLine"/>); the sweep for the kinds then
    /// tells the places past it —: the scan's own sweep starts there anew, where the sweep for the memo's kinds from where a
    /// load ends the data may stand in a comment or a string that holds that end — the data's first <c>endstream</c> —,
    /// which hides what follows on its line. Past the line's end both sweeps read tokens alike. The bytes are searched once
    /// for each such end (<see cref="ScanState.RawLineEnd"/>), each counted with the reads made for the memo's kinds, from
    /// the window or the file alike; once those reads have read as much as <see cref="MemoKindReadPasses"/> lets them, the
    /// place is taken to lie on that line, and the sweep for the kinds, at its bound too, holds it as taken in the data.
    /// </summary>
    private bool IsOnRawLine(ReadOnlySpan<byte> span, long windowStart, long at, ref ScanState scan)
    {
        if (scan.RawLineEnd >= 0)
        {
            return at < scan.RawLineEnd;
        }

        var from = Math.Max(scan.RawLineSearched, scan.RawUntil);

        while (from < at)
        {
            if (_scanKindBytes >= MemoKindReadBound)
            {
                return true;
            }

            // Each read holds the byte before it — RawUntil, where an endstream starts, lies past the file's first byte —: an
            // end of line right after any backslash goes on with the line, as a string runs on over it (SweepLine), whether a
            // string holds it or not; the sweep for the kinds tells the places past it.
            var start = from - 1;
            var asked = (int)Math.Min(EndStreamSearchChunk, at - from) + 1;
            var held = start >= windowStart && start - windowStart + asked <= span.Length;
            using var window = held ? PdfWindow.Empty : _source.GetWindow(start, asked);
            var bytes = held ? span.Slice((int)(start - windowStart), asked) : window.Memory.Span;
            var index = 1;
            var found = -1;

            while (index < bytes.Length && bytes[index..].IndexOfAny((byte)'\r', (byte)'\n') is var next and >= 0)
            {
                if (bytes[index + next - 1] != (byte)'\\')
                {
                    found = index + next;
                    break;
                }

                index += next + 1;
            }

            _scanKindBytes += found >= 0 ? found + 1 : bytes.Length;

            if (found >= 0)
            {
                scan.RawLineEnd = start + found;
                return false;
            }

            if (bytes.Length < asked)
            {
                return true;
            }

            from += bytes.Length - 1;
        }

        scan.RawLineSearched = from;
        return true;
    }

    /// <summary>
    /// Tells, for <see cref="KindAt"/>, how the memo holds the place at <paramref name="at"/>, past where a load ends a stream's
    /// data (<see cref="ScanState.KindUntil"/>) and short of where the scan stops reading that data as the bytes give it: a
    /// sweep from there, as the scan's own sweep runs between objects, which passes an object whose header it holds as taken
    /// between objects as the scan's passes one, and starts again wherever <see cref="ScanState.KindUntil"/> moves; an
    /// <c>xref</c> keyword told by a sweep ahead of it, which leaves it where it stood (<see cref="IsHiddenAhead"/>). The
    /// sweeps read what <see cref="MemoKindReadPasses"/> lets them (<see cref="SweepForKinds"/>); past that, the place is held
    /// as taken in the data.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ScannedPlaceKind SweepForKind(ReadOnlySpan<byte> span, long windowStart, long at, ref ScanState scan, bool ahead)
    {
        if (scan.KindSweptTo < scan.KindUntil)
        {
            (scan.KindSweptTo, scan.KindLine, scan.KindDepth) = (scan.KindUntil, LineState.Tokens, 0);
        }

        if (!ahead)
        {
            if (!SweepForKinds(span, windowStart, at, ref scan.KindSweptTo, ref scan.KindLine, ref scan.KindDepth, scan.Memo, scan.TokensFrom) ||
                scan.KindLine != LineState.Tokens)
            {
                return ScannedPlaceKind.Raw;
            }

            scan.KindCleanAt = at;
            return ScannedPlaceKind.Clean;
        }

        if (scan.KindAheadTo <= scan.KindSweptTo)
        {
            (scan.KindAheadTo, scan.KindAheadLine, scan.KindAheadDepth) = (scan.KindSweptTo, scan.KindLine, scan.KindDepth);
        }

        return SweepForKinds(span, windowStart, at, ref scan.KindAheadTo, ref scan.KindAheadLine, ref scan.KindAheadDepth, scan.Memo, scan.TokensFrom) &&
            scan.KindAheadLine == LineState.Tokens
            ? ScannedPlaceKind.Clean
            : ScannedPlaceKind.Raw;
    }

    /// <summary>
    /// Sweeps for the memo's kinds alone, as <see cref="Sweep"/> does, the bytes from <paramref name="sweptTo"/> to
    /// <paramref name="to"/>, each counted with the reads made for the memo's kinds (<see cref="_scanKindBytes"/>), from the
    /// window or the file alike, so that where a piece ends changes nothing of what they spend. False, nothing swept, once
    /// those reads have read as much as <see cref="MemoKindReadPasses"/> lets them: the places past there are held as taken
    /// in the data. A sweep is a bounded number of passes over the bytes it crosses: from where a load ends a stream's data
    /// to the places the scan takes before the next such end, once forward, once more where the scan learns that end past
    /// them (<see cref="TakeCleanSwept"/>), and once ahead for the <c>xref</c> keywords.
    /// </summary>
    private bool SweepForKinds(
        ReadOnlySpan<byte> span, long windowStart, long to, ref long sweptTo, ref LineState line, ref int depth, ScanMemo.Builder? memo, long floor)
    {
        if (to <= sweptTo)
        {
            return true;
        }

        if (_scanKindBytes >= MemoKindReadBound)
        {
            return false;
        }

        _scanKindBytes += to - sweptTo;
        Sweep(span, windowStart, to, 0, ref sweptTo, ref line, ref depth, memo, floor);
        return true;
    }

    /// <summary>
    /// Holds as taken between objects the places the memo took at <paramref name="from"/>, where a load ends a stream's data,
    /// or past it, and before <paramref name="to"/>, the scan learning that end only past them: those a sweep from there shows
    /// no comment nor string between objects holding (<see cref="SweepForKinds"/>), a run whose first and last places it so
    /// shows, a run across either bound keeping its kind; the others stay held as taken in the data, as do those past where
    /// the reads made for the memo's kinds reach their bound.
    /// </summary>
    /// <remarks>
    /// One sweep, forward, crosses the bytes up to the last place held once; unlike the sweep of the places the scan takes past
    /// that end (<see cref="SweepForKind"/>), it passes no object: a string of an object there that runs over its line, as a
    /// load reads it, is read as one the end of its line ends, which may hold a place after it as taken in the data.
    /// </remarks>
    /// <param name="span">The window the scan holds; empty for none.</param>
    /// <param name="windowStart">Where the window starts in the file.</param>
    /// <param name="from">Where a load ends the data.</param>
    /// <param name="to">Where the places held so end.</param>
    /// <param name="memo">Holds the places.</param>
    /// <param name="floor">Where the bytes the scan's last object left to read anew start (<see cref="Sweep"/>).</param>
    private void TakeCleanSwept(ReadOnlySpan<byte> span, long windowStart, long from, long to, ScanMemo.Builder memo, long floor)
    {
        var sweptTo = from;
        var line = LineState.Tokens;
        var depth = 0;

        // No window held: every byte is read from the file.
        windowStart = span.IsEmpty ? long.MaxValue : windowStart;

        for (var index = memo.IndexAtOrAfter(from); memo.TryGetPlaces(index, to, out var first, out var last, out var slots); index += slots)
        {
            if (first < 0)
            {
                continue;
            }

            if (!SweepForKinds(span, windowStart, first, ref sweptTo, ref line, ref depth, memo, floor) ||
                (line == LineState.Tokens && last != first && last < to && !SweepForKinds(span, windowStart, last, ref sweptTo, ref line, ref depth, memo, floor)))
            {
                return;
            }

            if (line == LineState.Tokens && last < to)
            {
                memo.ClearRaw(index);
            }
        }
    }

    /// <summary>
    /// Sweeps the bytes from where the sweep last stood, <paramref name="sweptTo"/>, to <paramref name="to"/>: where a comment
    /// or a string opens, and where it closes. Each byte is swept once: from the window where it holds them, from the file
    /// before it — a header found further back than its piece, or bytes no header nor keyword asked for while the piece
    /// before held them —, a piece at a time. The data of a stream whose length the scan could not confirm, before
    /// <paramref name="rawUntil"/>, is not swept. A window the source gives shorter than asked holds the end of the data
    /// (#52): what the sweep tells past it is not what the file holds, and a memo is whole only before there, or before
    /// <paramref name="floor"/> where sooner (<see cref="ScanMemo.Builder.EndAt"/>).
    /// </summary>
    private void Sweep(
        ReadOnlySpan<byte> span,
        long windowStart,
        long to,
        long rawUntil,
        ref long sweptTo,
        ref LineState line,
        ref int depth,
        ScanMemo.Builder? memo,
        long floor)
    {
        var from = Math.Max(sweptTo, rawUntil);

        while (from < to)
        {
            if (from >= windowStart)
            {
                var start = (int)Math.Min(from - windowStart, span.Length);
                from += SweepLine(span[start..], (int)Math.Min(to - from, span.Length - start), ref line, ref depth);
                break;
            }

            // The bytes after a piece's are read with it, as far as they tell an end-of-file marker that starts within it.
            var length = (int)Math.Min(ScanChunkSize - (EndOfFileMarker.Length - 1), Math.Min(to, windowStart) - from);
            var asked = (int)Math.Min(length + EndOfFileMarker.Length - 1L, _source.Length - from);
            using var window = _source.GetWindow(from, asked);

            if (window.Length < asked)
            {
                memo?.EndAt(from + window.Length, floor);
            }

            if (window.Length == 0)
            {
                break;
            }

            from += SweepLine(window.Memory.Span, Math.Min(length, window.Length), ref line, ref depth);
        }

        sweptTo = Math.Max(sweptTo, from);
    }

    /// <summary>
    /// Runs the state a load's lexer is in over the first <paramref name="length"/> bytes of <paramref name="bytes"/>, from
    /// <paramref name="state"/>: a comment runs to the end of its line, and a string, its parentheses balanced and a
    /// backslash escaping the byte after it, to its closing parenthesis. An end of line ends both: no object holds the
    /// bytes between objects, where a string has no business, and a line is read as its tokens, as an object's header is
    /// (<see cref="ReadHeaderBackwards"/>). The end-of-file marker <c>%%EOF</c> is a comment that ends with it, a writer
    /// gluing the next update to it; the bytes past <paramref name="length"/> are read only to tell it.
    /// </summary>
    /// <returns>How far the bytes were read: <paramref name="length"/>, or past it, by the byte an escape at its end takes
    /// or the rest of an end-of-file marker that starts before it.</returns>
    private static int SweepLine(ReadOnlySpan<byte> bytes, int length, ref LineState state, ref int depth)
    {
        var at = 0;

        while (at < length)
        {
            var rest = bytes[at..length];
            int found;

            switch (state)
            {
                case LineState.Comment:
                    found = rest.IndexOfAny((byte)'\r', (byte)'\n');

                    if (found < 0)
                    {
                        return length;
                    }

                    state = LineState.Tokens;
                    break;

                case LineState.String:
                    found = rest.IndexOfAny(StringBytes);

                    if (found < 0)
                    {
                        return length;
                    }

                    switch (rest[found])
                    {
                        case (byte)'\\':
                            found++;
                            break;
                        case (byte)'(':
                            depth++;
                            break;
                        case (byte)')':
                            state = --depth == 0 ? LineState.Tokens : state;
                            break;
                        default:
                            state = LineState.Tokens;
                            break;
                    }

                    break;

                default:
                    found = rest.IndexOfAny((byte)'%', (byte)'(');

                    if (found < 0)
                    {
                        return length;
                    }

                    if (bytes[(at + found)..].StartsWith(EndOfFileMarker))
                    {
                        found += EndOfFileMarker.Length - 1;
                        break;
                    }

                    state = rest[found] == (byte)'%' ? LineState.Comment : LineState.String;
                    depth = 1;
                    break;
            }

            at += found + 1;
        }

        return at;
    }

    /// <summary>The bytes that change a string's state as a sweep reads it: an escape, a parenthesis, an end of line.</summary>
    private static ReadOnlySpan<byte> StringBytes => "\\()\r\n"u8;

    /// <summary>
    /// Delimits the object whose header starts at <paramref name="at"/>, as a load reads it: its value, then, for a stream,
    /// its data where its direct <c>/Length</c> is confirmed by an <c>endstream</c> after it.
    /// </summary>
    /// <remarks>
    /// The header and value are lexed, nothing built: a token at a time, the containers counted, the keys of the dictionary
    /// a stream's is read for <c>/Length</c> and <c>/Type</c>. A value that runs past the bytes given is read again in a window
    /// from its header, eight times larger each time, as long as it stays within
    /// <see cref="PdfReaderLimits.MaxObjectLength"/>, the bound a load reads it within; past it, or where the header or
    /// value is not one a load reads, the object is not delimited, and what follows its header is read as the bytes give it,
    /// the headers within what its lexing read taken undelimited (<see cref="ScanState.UndelimitedUntil"/>). A window the
    /// source gives shorter than asked holds the end of the data (#52), and ends a memo there
    /// (<see cref="ScanMemo.Builder.EndAt"/>).
    /// </remarks>
    /// <param name="at">Where the header starts in the file.</param>
    /// <param name="span">The piece the scan holds.</param>
    /// <param name="windowStart">Where the piece starts in the file.</param>
    /// <param name="endsData">Whether <paramref name="span"/> runs to the end of the file.</param>
    /// <param name="scan">Where the scan stands.</param>
    private ObjectExtent DelimitObject(long at, ReadOnlySpan<byte> span, long windowStart, bool endsData, ref ScanState scan)
    {
        var bound = (long)_guard.Bound(PdfLimit.Object);
        var buffered = at >= windowStart ? span[(int)(at - windowStart)..] : [];
        var buffersToEnd = endsData;

        // No more is lexed than the bound, however much the piece holds: where an object past it is let go does not depend
        // on where its piece ends.
        if (buffered.Length > bound)
        {
            buffered = buffered[..(int)bound];
            buffersToEnd = false;
        }

        var bounds = buffered.IsEmpty ? ObjectBounds.Cut : DelimitWithin(buffered, buffersToEnd);
        var size = Math.Max(XRefWindow, 2L * buffered.Length);
        var lexed = (long)buffered.Length;

        // A value the bytes lexed cut, which already reach the bound, runs past it.
        while (bounds.Kind == BoundsKind.Cut)
        {
            if (lexed >= bound)
            {
                scan.UndelimitedUntil = at + lexed;
                return default;
            }

            var asked = (int)Math.Min(Math.Min(size, bound), _source.Length - at);
            using var window = _source.GetWindow(at, asked);
            var toEnd = window.Length < asked || at + window.Length >= _source.Length;
            lexed = window.Length;

            if (window.Length < asked)
            {
                scan.Memo?.EndAt(at + window.Length, scan.TokensFrom);
            }

            bounds = DelimitWithin(window.Memory.Span, toEnd);
            size *= 8;
        }

        // What a load reads of the object, its header and value or its stream's dictionary, lies within the guard's bound.
        var extent = bounds.Kind switch
        {
            BoundsKind.Value when bounds.End <= bound => new ObjectExtent(ExtentKind.Value, at + bounds.End, -1, false),
            BoundsKind.Stream when bounds.DataStart <= bound => ConfirmStream(at, bounds, buffered, span, windowStart, ref scan),
            BoundsKind.Runaway when bounds.End <= bound => new ObjectExtent(ExtentKind.RunawayString, at + bounds.End, -1, false),
            _ => default,
        };

        if (extent.Kind is ExtentKind.Unknown or ExtentKind.RunawayString)
        {
            scan.UndelimitedUntil = at + Math.Max(bounds.End, bounds.DataStart);
        }

        if (extent.Kind == ExtentKind.Value)
        {
            scan.Values[(int)(scan.ValuesPassed++ & (ScanState.ValueCount - 1))] = at;
        }

        return extent;
    }

    /// <summary>
    /// Says where the stream whose header starts at <paramref name="at"/> ends: past the <c>endstream</c> that follows its
    /// direct <c>/Length</c>, white space and comments between, as many as there are, read as a load reads them (#174), or
    /// that follows the length its indirect one's object holds, where the file's bytes give that object
    /// (<see cref="ConfirmIndirectLength"/>, #363); its data starting with a file's header, where that file's bytes end it
    /// (<see cref="AttachedFileEnd"/>, #512); or, its length not confirmed, where the memo stops counting the places
    /// the scan takes in its data as taken there (<see cref="ScanState.KindUntil"/>): where a load ends its data, as far as
    /// the file's bytes tell, where they show that no <c>endstream</c> follows the length, a length past the end of the
    /// file too (<see cref="DataEndWithoutEndStream"/>), or nowhere they tell yet — nowhere, for a rebuild's scan, which
    /// keeps no memo and makes no read for its kinds. The scan itself reads an unconfirmed stream's data as the bytes give
    /// it, up to its first <c>endstream</c>, wherever a load ends it (<see cref="ScanState.Passed"/>). A read the source
    /// gives short of the keyword leaves the stream unconfirmed (<see cref="EndStreamUndecided"/>), and so does a missing
    /// <c>/Length</c>, or a direct one that is no length; for the memo's kinds, an indirect one the scan does not confirm
    /// is read from its object, which the scan looks for from the first header or <c>trailer</c> keyword past the data's
    /// start on (<see cref="EndDataAtLengthObject"/>), where no stretch whose places the memo counts as taken in data
    /// reaches past that start, or where it lies in the data of the stream the scan awaits the length's object of. The data
    /// of an attached file (<see cref="StartsAttachedFile"/>) ends that wait, and its direct length ends it only where its
    /// object's end follows (<see cref="EndsObjectAt"/>).
    /// </summary>
    /// <remarks>
    /// The white space a first read cannot see past is read on with the scan's own reads past direct lengths, which
    /// <see cref="PdfReaderLimits.MaxRebuildReadPasses"/> bounds (<see cref="_scanGapBytes"/>), apart from the reads that
    /// confirm indirect lengths, from the loads' searches and from the reads made for the memo's kinds, and nothing is
    /// kept of it: a file of a million stream
    /// headers holds the scan to the time of a few readings of it, and no more memory than one. Once those reads have
    /// read as much as they may — crafted headers whose lengths end in long white space, or the streams an attached
    /// file's bytes spell in data the scan does not confirm —, a length a first read cannot confirm is not, and the data
    /// of every stream the scan cannot confirm from then on is read as an intact stream's (<see cref="ScanState.Passed"/>):
    /// which ones depends on the order the scan meets them in.
    /// </remarks>
    /// <param name="at">Where the header starts in the file.</param>
    /// <param name="bounds">What the lexing of the header and dictionary found.</param>
    /// <param name="buffered">The bytes from <paramref name="at"/> the scan holds already.</param>
    /// <param name="span">The piece the scan holds.</param>
    /// <param name="windowStart">Where the piece starts in the file.</param>
    /// <param name="scan">Where the scan stands.</param>
    private ObjectExtent ConfirmStream(
        long at, ObjectBounds bounds, ReadOnlySpan<byte> buffered, ReadOnlySpan<byte> span, long windowStart, ref ScanState scan)
    {
        var dataStart = at + bounds.DataStart;
        var inAwaitedData = scan.PendingFrom >= 0 && !scan.PendingAttached && dataStart < scan.PendingUntil;
        scan.PendingUntil = Math.Min(scan.PendingUntil, dataStart);

        // The search for an indirect length's object reads further in an attached file's data than in another stream's: the
        // data is told first, in a rebuild's scan as in a memo's, so that both confirm the same streams.
        var indirect = bounds.Length < 0 && bounds.LengthObject >= 0;
        var header = !bounds.EmbeddedFile && indirect && StartsAttachedFile(span, windowStart, dataStart);
        var attached = bounds.EmbeddedFile || header;

        if (indirect && ConfirmIndirectLength(dataStart, bounds.LengthObject, attached, span, windowStart, ref scan) is var confirmed and >= 0)
        {
            scan.LengthObject = -1;
            return new ObjectExtent(ExtentKind.Stream, confirmed, dataStart, bounds.CrossReferenceStream);
        }

        var dataEnd = DeclaredEnd(dataStart, bounds.Length);
        var keywordEnd = -1L;

        // What a length the scan cannot confirm says decides only the memo's kinds: a rebuild's scan, which keeps none,
        // reads neither the length's object nor where a load ends the data (#361). A stream whose data starts in the data
        // of the stream the scan awaits, but an attached file's, reads its own, in that stream's place.
        var awaitsLength = scan.Memo is not null && bounds.Length < 0 && (scan.KindUntil <= dataStart || inAwaitedData);
        scan.LengthObject = awaitsLength ? bounds.LengthObject : -1;

        if (bounds.Length >= 0 && dataEnd < _source.Length)
        {
            Span<byte> tail = stackalloc byte[PdfObjectParser.EndObjLookahead];
            var length = (int)Math.Min(tail.Length, _source.Length - dataEnd);
            int read;

            if (dataEnd - at + length <= buffered.Length)
            {
                buffered.Slice((int)(dataEnd - at), length).CopyTo(tail);
                read = length;
            }
            else
            {
                read = _source.Fill(dataEnd, tail[..length]);
            }

            var end = StreamEnds.ReadEnd(tail[..read], dataEnd + read >= _source.Length);

            if (end.Kind == StreamEndKind.EndStream)
            {
                keywordEnd = dataEnd + end.KeywordEnd;
            }
            else if (end.Kind == StreamEndKind.Undecided)
            {
                var next = NextSignificant(dataEnd, ref _scanGapBytes, ScanReadBound, PdfObjectParser.EndObjLookahead);
                keywordEnd = next >= 0 ? EndStreamTokenEnd(next, ref _scanGapBytes, ScanReadBound) : EndStreamUndecided;
            }
        }

        if (keywordEnd >= 0)
        {
            return new ObjectExtent(ExtentKind.Stream, keywordEnd, dataStart, bounds.CrossReferenceStream);
        }

        // Data that starts with a file's header is that file's up to where the file's bytes say it ends, whatever its length
        // says: neither its objects nor its trailers are the document's (#512). Told in a rebuild's scan as in a memo's.
        header = header || ((bounds.EmbeddedFile || !indirect) && StartsAttachedFile(span, windowStart, dataStart));
        attached = attached || header;

        if (header && keywordEnd != EndStreamUndecided && AttachedFileEnd(dataStart, bounds.Length < 0 || dataEnd >= _source.Length || EndsFileInEndStream(dataEnd), span, windowStart, ref scan) is var fileEnd and >= 0)
        {
            if (scan.Memo is not null)
            {
                EndAwaitedData(span, windowStart, ref scan);
            }

            scan.LengthObject = -1;
            return new ObjectExtent(ExtentKind.Stream, fileEnd, dataStart, bounds.CrossReferenceStream);
        }

        // A rebuild's scan tells an attached file's data too, whose trailers are none of the document's (ScanState.AttachedUntil).
        if (scan.Memo is null)
        {
            return new ObjectExtent(ExtentKind.UnconfirmedStream, -1, dataStart, bounds.CrossReferenceStream, attached);
        }

        // The data of an attached file holds objects of its own, which no stream the scan awaits the length's object of
        // takes for its own: it ends that wait.
        scan.LengthAttached = attached;

        if (attached)
        {
            EndAwaitedData(span, windowStart, ref scan);
        }

        if (bounds.Length < 0 || keywordEnd == EndStreamUndecided)
        {
            return new ObjectExtent(ExtentKind.UnconfirmedStream, -1, dataStart, bounds.CrossReferenceStream);
        }

        // An attached file's data ends where its direct length does only where its object's end follows, its endstream lost:
        // its places up to there are its own, past its first endstream too.
        var loadEnd = attached
            ? EndsObjectAt(span, windowStart, dataEnd) ? dataEnd : -1
            : DataEndWithoutEndStream(dataStart, dataEnd, ref scan);
        return new ObjectExtent(ExtentKind.UnconfirmedStream, loadEnd, dataStart, bounds.CrossReferenceStream, attached);
    }

    /// <summary>
    /// Gives where the <c>endstream</c> ends that follows the data starting at <paramref name="dataStart"/> of a stream
    /// whose indirect <c>/Length</c> names <paramref name="lengthObject"/>, read from an object of that number the file's
    /// bytes give, where an <c>endstream</c> follows the length it holds, white space and comments between, as one follows
    /// a direct length the scan confirms (<see cref="EndAfterLength"/>): the newest of the last values the scan passed in
    /// its revision that is that object and holds a length (<see cref="TryReadLastValue"/>), whose length alone decides;
    /// where none is, a header of that number past the data's first <c>endstream</c>, short of the first revision's end
    /// past it, whose object holds a length (<see cref="FindLengthHeader"/>) — the first header there, for data that is not
    /// an attached file's (<paramref name="attached"/>), and none where the end of a revision lies between such data's start
    /// and that <c>endstream</c>, which then lies in a later revision, a damage having taken the stream's own (#391),
    /// as the search for it tells (<see cref="FindEndStream"/>). -1 where none does, where <paramref name="lengthObject"/> is -1,
    /// and once the reads that confirm indirect lengths have read as much as <see cref="LengthSearchReadPasses"/> lets them
    /// (<see cref="_scanLengthBytes"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A stream so confirmed is passed as one whose direct length an <c>endstream</c> confirms: its data is the stream's, up to
    /// that <c>endstream</c>, and nothing in it is taken — an attached file's text, its own object headers and a trailer it
    /// spells in a comment are its bytes, not the file's (#363). A writer puts a stream's length object a few objects before
    /// the stream or right after it, where the search finds it — but after an attached file whose data runs on more than
    /// <see cref="LengthHeaderSearchLength"/> bytes past its first <c>endstream</c>, which, in an uncompressed attached PDF,
    /// is its own first stream's.
    /// </para>
    /// <para>
    /// The object is read from the file's bytes alone, never through an index, so that a scan for the memo and a rebuild's
    /// confirm the same streams whatever was read before, and from the piece the scan holds where it holds them, which gives
    /// the same bytes. It may be another object of that number than the one a load reads — an older revision's, one an
    /// attached file spells —: its length confirms nothing unless an <c>endstream</c> follows where it ends the data, as a
    /// direct length an attached file spells confirms nothing unless one does. A length nothing confirms leaves the stream
    /// unconfirmed, its data read as before (<see cref="ScanState.Passed"/>). The values passed before the revision's start
    /// are not read (<see cref="TryReadLastValue"/>), nor the headers past the end of a revision
    /// (<see cref="FirstRevisionEnd"/>). A value that gives a length no <c>endstream</c> follows — a damage that moved the
    /// bytes, its object written right before the stream — ends the search: no header past the data is tried.
    /// </para>
    /// <para>
    /// Its bounds — the last <see cref="ScanState.ValueCount"/> values, the <see
    /// cref="PdfObjectParser.EndObjLookahead"/> bytes read of an object, the <see cref="LengthHeaderSearchLength"/>
    /// bytes searched, the <see cref="LengthHeaderLookBehind"/> bytes each read repeats, the reads all searches may make
    /// together (<see cref="LengthSearchReadPasses"/>) — are not guards (ADR 34): a valid file reaches this search only
    /// through a rebuild, which a reported guard sent it to and whose raising reads it through its index, and past a bound
    /// the scan reads the stream as before the search existed, and reports nothing.
    /// </para>
    /// </remarks>
    private long ConfirmIndirectLength(long dataStart, long lengthObject, bool attached, ReadOnlySpan<byte> span, long windowStart, ref ScanState scan)
    {
        if (lengthObject < 0 || _scanLengthBytes >= LengthSearchReadBound)
        {
            return -1;
        }

        // Not a guard, as the remarks say: a length object more values back, or holding its integer past the bytes read
        // of it, leaves the stream read as before.
        if (TryReadLastValue(span, windowStart, lengthObject, ref scan, out var length))
        {
            return EndAfterLength(dataStart, length, span, windowStart);
        }

        var held = dataStart >= windowStart && dataStart - windowStart < span.Length ? span[(int)(dataStart - windowStart)..] : [];
        var firstEnd = FindEndStream(dataStart, held, ref scan);

        // Past a revision's end that the data of a stream no attached file's holds, its first endstream and the headers past
        // it are a later revision's: a damage took the stream's own endstream (#391).
        if (!attached && scan.EndStreamRevisionEnd >= dataStart)
        {
            return -1;
        }

        return FindLengthHeader(dataStart, firstEnd, lengthObject, attached, span, windowStart);
    }

    /// <summary>
    /// Searches the file from <paramref name="from"/>, the first <c>endstream</c> of the data that starts at <paramref
    /// name="dataStart"/>, for a header of <paramref name="lengthObject"/>, read back from its <c>obj</c> as the scan
    /// reads one (<see cref="ReadHeaderBackwards"/>) — the byte before its number ending a token, white space or
    /// comments between its tokens —, whose object holds a length (<see cref="TryReadLengthObject"/>), and stops at the
    /// first: gives where the <c>endstream</c> that follows that length ends (<see cref="EndAfterLength"/>), or -1
    /// where none does. In an attached file's data (<paramref name="attached"/>), whose own objects lie past its first
    /// <c>endstream</c>, a header of another number, or whose object holds no length, is passed; past another stream's,
    /// the first header decides, and one of another number, whose object holds no length, or that the search cannot read
    /// back gives -1: the next object, past the stream, is the length's, or the search would cross into what other
    /// streams and other revisions hold. -1 too where the end of a revision of the file lies between
    /// <paramref name="from"/> and such a header (<see cref="FirstRevisionEnd"/>) — <paramref name="from"/> lies in a later
    /// revision than the data where a damage took a revision's last stream's own <c>endstream</c> (#391) —, where none
    /// lies within <see cref="LengthHeaderSearchLength"/> bytes of <paramref name="from"/>, where a read the source gives
    /// short ends the search, or once the reads that confirm indirect lengths have read as much as they may.
    /// </summary>
    /// <remarks>
    /// The bytes are searched in reads that grow from <see cref="PdfObjectParser.EndObjLookahead"/> to
    /// <see cref="EndStreamSearchChunk"/> bytes, each twice the one before and repeating the last
    /// <see cref="LengthHeaderLookBehind"/> bytes of the one before, which a walk back from a keyword the one before cut
    /// reads; a walk that runs back past the start of a read is none. They come from the piece the scan holds where it
    /// holds a read whole, from the source otherwise: every byte searched is counted (<see cref="_scanLengthBytes"/>), so
    /// that where the piece ends changes neither what the search spends nor what it finds (#171). A header is read as the
    /// scan reads one, not looked for as the text <c>N G obj</c>: a writer that puts each token on a line of its own,
    /// <c>9</c>, <c>0</c> and <c>obj</c>, wrote 30 streams of a corpus file so, whose length objects a search for the
    /// text missed, which would leave those streams unconfirmed. A writer that puts the length objects in an object
    /// stream writes none past the stream: the first header tells, a few bytes on.
    /// </remarks>
    private long FindLengthHeader(long dataStart, long from, long lengthObject, bool attached, ReadOnlySpan<byte> span, long windowStart)
    {
        var limit = Math.Min(_source.Length, from + LengthHeaderSearchLength);
        var position = from;
        var next = from;
        var size = PdfObjectParser.EndObjLookahead;

        while (position < limit && _scanLengthBytes < LengthSearchReadBound)
        {
            var asked = (int)Math.Min(size, limit - position);
            size = Math.Min(2 * size, EndStreamSearchChunk);
            var held = position >= windowStart && position - windowStart + asked <= span.Length;
            using var window = held ? PdfWindow.Empty : _source.GetWindow(position, asked);
            var bytes = held ? span.Slice((int)(position - windowStart), asked) : window.Memory.Span;
            _scanLengthBytes += bytes.Length;

            // A keyword the read before held whole was tried there; a revision's end the read before cut is read whole here.
            var index = (int)(next - position);
            var revisionEnd = FirstRevisionEnd(bytes, position);

            while (index < bytes.Length && bytes[index..].IndexOf(ObjKeyword) is var found and >= 0)
            {
                index += found;

                if (revisionEnd >= 0 && index > revisionEnd)
                {
                    return -1;
                }

                var walk = ReadHeaderBackwards(bytes, index, startsData: false, signsBeforeUnknown: false, out var number, out var generation, out var headerStart, out _);

                // The first length that header gives decides: a stream whose length a damage made wrong is searched no
                // further, which would read a mebibyte past each such stream.
                if (walk == HeaderWalk.Header && PackObject(number, generation) == lengthObject &&
                    TryReadLengthObject(bytes, position, position + headerStart, lengthObject, out var length))
                {
                    return EndAfterLength(dataStart, length, span, windowStart);
                }

                if (!attached && walk != HeaderWalk.None)
                {
                    return -1;
                }

                index++;
            }

            if (revisionEnd >= 0 || bytes.Length < asked || position + bytes.Length >= limit)
            {
                break;
            }

            next = position + bytes.Length - (ObjKeyword.Length - 1);
            position += bytes.Length - LengthHeaderLookBehind;
        }

        return -1;
    }

    /// <summary>
    /// Gives where, in <paramref name="bytes"/>, a read the search for a length's object made at <paramref name="position"/>
    /// (<see cref="FindLengthHeader"/>), the first end-of-file marker <c>%%EOF</c> starts that ends a revision of the file
    /// (<see cref="EndsRevision"/>); -1 where none does. The marker an attached file ends with, before its stream's
    /// <c>endstream</c>, ends no revision.
    /// </summary>
    /// <remarks>
    /// Not a guard (<see cref="ConfirmIndirectLength"/>): each revision of a valid file ends at its marker — a linearized
    /// file's first-page marker aside —, and the objects past it are a later revision's, which may write the length's object
    /// again for a stream it rewrites, its length ending the older stream's data at another stream's <c>endstream</c>, as the
    /// values the scan passed before a revision's end may (<see cref="TryReadLastValue"/>). An attached file whose own
    /// marker no <c>endstream</c> follows within those 64 bytes — updated incrementally, linearized with a first-page
    /// cross-reference stream, with padding after its last marker longer than them, or holding a marker in a string a header
    /// follows within them — has the search stop there too, and the stream is read as before the search existed — a
    /// confirmation lost, never a wrong one. A first-page cross-reference table's marker precedes the attached file's first
    /// <c>endstream</c>, where the search starts.
    /// </remarks>
    private int FirstRevisionEnd(ReadOnlySpan<byte> bytes, long position)
    {
        for (var from = 0; bytes[from..].IndexOf(EndOfFileMarker) is var found and >= 0; from += found + 1)
        {
            if (EndsRevision(bytes, from + found, position, counted: true))
            {
                return from + found;
            }
        }

        return -1;
    }

    /// <summary>
    /// Determines whether the end-of-file marker at <paramref name="marker"/> in <paramref name="bytes"/>, read at
    /// <paramref name="position"/>, ends a revision of the file (<see cref="FirstRevisionEnd"/>): no <c>endstream</c> lies
    /// whole within the <see cref="PdfObjectParser.EndObjLookahead"/> bytes past it before the first <c>obj</c> there that is
    /// a whole token, as a header's is — from <paramref name="bytes"/> where they hold them, from the file otherwise, counted
    /// with the reads that confirm indirect lengths (<see cref="_scanLengthBytes"/>) where <paramref name="counted"/> says,
    /// for the search for a length's object, whose reads all count; not for the search for an <c>endstream</c>, whose reads
    /// none does, which reads at most 64 bytes past each of the few markers the last bytes of one of its reads hold.
    /// </summary>
    /// <remarks>
    /// The marker an attached file ends with is followed by its stream's <c>endstream</c>, white space between, or bytes
    /// past the marker — junk, a Ctrl-Z, a second marker —, and a marker in its text by the rest of a stream of its own;
    /// a revision's is followed by the next revision's first header, or by the end of the file (#391). Not a guard
    /// (<see cref="ConfirmIndirectLength"/>): a marker whose <c>endstream</c> lies farther ends a revision, and the stream
    /// is read as before the search existed.
    /// </remarks>
    private bool EndsRevision(ReadOnlySpan<byte> bytes, int marker, long position, bool counted)
    {
        Span<byte> after = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var markerEnd = marker + EndOfFileMarker.Length;
        var wanted = (int)Math.Min(after.Length, _source.Length - (position + markerEnd));
        var held = markerEnd + wanted <= bytes.Length;
        ReadOnlySpan<byte> following = held ? bytes.Slice(markerEnd, wanted) : after[.._source.Fill(position + markerEnd, after[..wanted])];
        _scanLengthBytes += held || !counted ? 0 : wanted;
        var endStream = following.IndexOf(StreamEnds.EndStreamKeyword);
        return endStream < 0 || HoldsObjToken(following[..endStream], 0, endStream);
    }

    /// <summary>
    /// How many bytes each read of the search for a length's object (<see cref="FindLengthHeader"/>) repeats of the one
    /// before: those a walk back from a keyword the read before cut reads, the two numbers of a header and the white
    /// space between them, as long as a header has, but for comments between its tokens. Less than the first read, so
    /// that each read moves the search on. Not a guard (<see cref="ConfirmIndirectLength"/>): a header whose walk back
    /// crosses a read by more leaves the stream read as before.
    /// </summary>
    private const int LengthHeaderLookBehind = 32;

    /// <summary>
    /// How many bytes past a stream's data's first <c>endstream</c> the search for its length's object reads (<see
    /// cref="FindLengthHeader"/>): a piece of the scan. In an attached file's data, whose own objects lie between, that
    /// <c>endstream</c> is, for an uncompressed attached PDF, its own first stream's, so that the length object after such
    /// a file larger than about this many bytes is not found; past another stream's data, the first header within it decides. Not a
    /// guard (<see cref="ConfirmIndirectLength"/>): a length object farther leaves the stream read as before.
    /// </summary>
    private const int LengthHeaderSearchLength = ScanChunkSize;

    /// <summary>
    /// Gives where the <c>endstream</c> ends that follows <paramref name="length"/> bytes of data from
    /// <paramref name="dataStart"/>, white space and comments between, as many as there are (#174) — the first bytes from
    /// the piece the scan holds where it holds them, those past them read on —; -1 where none does, or where the bytes do
    /// not tell: a read the source gives short, or the reads that confirm indirect lengths at their bound
    /// (<see cref="LengthSearchReadPasses"/>), every byte read counted with them (<see cref="_scanLengthBytes"/>).
    /// </summary>
    private long EndAfterLength(long dataStart, long length, ReadOnlySpan<byte> span, long windowStart)
    {
        var dataEnd = DeclaredEnd(dataStart, length);

        if (dataEnd >= _source.Length)
        {
            return -1;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var wanted = (int)Math.Min(bytes.Length, _source.Length - dataEnd);
        ReadOnlySpan<byte> held = dataEnd >= windowStart && dataEnd - windowStart + wanted <= span.Length
            ? span.Slice((int)(dataEnd - windowStart), wanted)
            : bytes[.._source.Fill(dataEnd, bytes[..wanted])];
        _scanLengthBytes += wanted;
        var end = StreamEnds.ReadEnd(held, dataEnd + held.Length >= _source.Length);

        if (end.Kind == StreamEndKind.EndStream)
        {
            return dataEnd + end.KeywordEnd;
        }

        var next = end.Kind == StreamEndKind.Undecided ? NextSignificant(dataEnd, ref _scanLengthBytes, LengthSearchReadBound, PdfObjectParser.EndObjLookahead) : -1;
        return next >= 0 && EndStreamTokenEnd(next, ref _scanLengthBytes, LengthSearchReadBound) is var keywordEnd and >= 0 ? keywordEnd : -1;
    }

    /// <summary>
    /// Reads, at <paramref name="position"/>, the object that holds an indirect <c>/Length</c> naming
    /// <paramref name="lengthObject"/> as the file's bytes give it: its header, a non-negative integer and <c>endobj</c>,
    /// white space and comments between, within <see cref="PdfObjectParser.EndObjLookahead"/> bytes — from the window the
    /// scan holds where it holds them —; false for anything else, a read the source gives short of them included.
    /// </summary>
    /// <param name="span">The window the scan holds.</param>
    /// <param name="windowStart">Where the window starts in the file.</param>
    /// <param name="position">Where the header starts in the file.</param>
    /// <param name="lengthObject">The object the <c>/Length</c> names (<see cref="PackObject"/>), or -1 for none.</param>
    /// <param name="length">The integer the object holds, where it is one.</param>
    private bool TryReadLengthObject(ReadOnlySpan<byte> span, long windowStart, long position, long lengthObject, out long length)
    {
        length = -1;

        if (lengthObject < 0 || position < 0 || position >= _source.Length)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var wanted = (int)Math.Min(bytes.Length, _source.Length - position);
        ReadOnlySpan<byte> held = position >= windowStart && position - windowStart + wanted <= span.Length
            ? span.Slice((int)(position - windowStart), wanted)
            : bytes[.._source.Fill(position, bytes[..wanted])];
        var lexer = new PdfLexer(held);
        var number = lexer.Read();
        var generation = lexer.Read();

        if (number.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer || PackObject(number.Integer, generation.Integer) != lengthObject)
        {
            return false;
        }

        var keyword = lexer.Read();
        var value = lexer.Read();
        var close = lexer.Read();
        length = value.Integer;
        return keyword.IsKeyword("obj"u8) && value.Kind == PdfTokenKind.Integer && length >= 0 && close.IsKeyword("endobj"u8) &&
            (close.End < held.Length || position + held.Length >= _source.Length);
    }

    /// <summary>
    /// Gives an object number and generation as one value, the number times 65,536 plus the generation; or -1 for a pair no
    /// reference may name (<see cref="PdfObjectId.MaxNumber"/>, <see cref="PdfObjectId.MaxGeneration"/>). Number 0, which
    /// a reference may name, the head of the free list, packs as any other: it matches no header the scan takes, whose
    /// number is 1 at least, so that the scan never meets such a length's object.
    /// </summary>
    private static long PackObject(long number, long generation) =>
        number is >= 0 and <= PdfObjectId.MaxNumber && generation is >= 0 and <= PdfObjectId.MaxGeneration ? (number << 16) | generation : -1;

    /// <summary>
    /// Where the bytes do not tell whether an <c>endstream</c> follows a declared length (<see cref="EndStreamTokenEnd"/>,
    /// <see cref="ConfirmStream"/>): a read the source gave shorter than asked, before the keyword or within it, or the
    /// scan's reads that confirm streams' lengths at their bound, before the keyword or within the run of regular
    /// characters it starts.
    /// </summary>
    private const long EndStreamUndecided = -2;

    /// <summary>
    /// Gives where the token that starts at <paramref name="position"/> ends, the <c>endstream</c> keyword a stream's data
    /// ends at, whole as a load lexes it — "endstreamx" too —; -1 where the bytes show that none starts; or
    /// <see cref="EndStreamUndecided"/> where they do not tell (<see cref="RegularRunEnd"/>, its reads counted in
    /// <paramref name="spent"/>, which <paramref name="bound"/> bounds): a read cut short where the
    /// source's data ends is not taken for a stream that lost
    /// its <c>endstream</c>, past whose data a load ends elsewhere the memo would count places as taken between objects
    /// (#52).
    /// </summary>
    private long EndStreamTokenEnd(long position, ref long spent, long bound)
    {
        if (position >= _source.Length)
        {
            return -1;
        }

        Span<byte> bytes = stackalloc byte[PdfObjectParser.EndObjLookahead];
        var read = _source.Fill(position, bytes[..(int)Math.Min(bytes.Length, _source.Length - position)]);
        var end = StreamEnds.ReadEnd(bytes[..read], position + read >= _source.Length);

        // The keyword glued to a run of regular characters longer than the read ends where the run does, read on with the
        // scan's reads that confirm streams' lengths.
        return end.Kind switch
        {
            StreamEndKind.EndStream => position + end.KeywordEnd,
            StreamEndKind.Undecided when bytes[..read].StartsWith(StreamEnds.EndStreamKeyword) => RegularRunEnd(position + read, ref spent, bound),
            StreamEndKind.Undecided => EndStreamUndecided,
            _ => -1,
        };
    }

    /// <summary>
    /// Gives where the run of regular characters at <paramref name="position"/> ends, read with the scan's reads that
    /// confirm streams' lengths, the kind <paramref name="spent"/> counts (<see cref="_scanGapBytes"/>,
    /// <see cref="_scanLengthBytes"/>); <see cref="EndStreamUndecided"/> once those have read as much as
    /// <paramref name="bound"/> lets them, or where a window the source gives empty ends the run's reading.
    /// </summary>
    private long RegularRunEnd(long position, ref long spent, long bound)
    {
        var size = PdfObjectParser.EndObjLookahead;

        while (position < _source.Length)
        {
            if (spent >= bound)
            {
                return EndStreamUndecided;
            }

            using var window = _source.GetWindow(position, (int)Math.Min(size, _source.Length - position));
            var span = window.Memory.Span;

            if (span.IsEmpty)
            {
                return EndStreamUndecided;
            }

            spent += span.Length;

            for (var i = 0; i < span.Length; i++)
            {
                if (!PdfCharacters.IsRegular(span[i]))
                {
                    return position + i;
                }
            }

            position += span.Length;
            size = Math.Min(2 * size, EndStreamSearchChunk);
        }

        return _source.Length;
    }

    /// <summary>
    /// Lexes the object header at the start of <paramref name="bytes"/> and the value after it, and says where the value
    /// ends, or, for a dictionary that <c>stream</c> follows, where its data starts, with its direct <c>/Length</c> and
    /// whether it gives <c>/Type /XRef</c> or <c>/Type /EmbeddedFile</c>.
    /// </summary>
    /// <remarks>
    /// A value is read as the parser reads one: a reference is three tokens, and an integer that a second integer and
    /// <c>obj</c> follow is the next object's header, which ends this one where it starts, inside a container too (#230); a
    /// <c>/Length</c> that a generation and <c>R</c> follow is indirect. A keyword that ends an object or a stream inside a
    /// container, or a string that runs past its object's end (<see cref="IsRunaway"/>), leaves the value undelimited, and so
    /// does a comment that holds the word <c>obj</c> before the value or inside it (<see cref="SkipGap"/>). A <c>/Length</c>
    /// whose generation and <c>R</c> follow a pair no reference may name (<see cref="PackObject"/>) is direct, as a load
    /// reads it: the number, the generation and <c>R</c> skipped as tokens no key names.
    /// </remarks>
    private static ObjectBounds DelimitWithin(ReadOnlySpan<byte> bytes, bool endsData)
    {
        var lexer = new PdfLexer(bytes);
        var number = lexer.Read();
        var generation = lexer.Read();
        var keyword = lexer.Read();

        if (!endsData && keyword.End >= bytes.Length)
        {
            return ObjectBounds.Cut;
        }

        if (number.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer || !keyword.IsKeyword("obj"u8))
        {
            return ObjectBounds.Undelimited(keyword.End);
        }

        switch (SkipGap(ref lexer, bytes, endsData))
        {
            case GapEnd.Cut:
                return ObjectBounds.Cut;
            case GapEnd.Word:
                return ObjectBounds.Undelimited(lexer.Position);
        }

        var first = lexer.Read();

        if (first.Kind == PdfTokenKind.EndOfInput || (!endsData && first.End >= bytes.Length))
        {
            return endsData ? ObjectBounds.Undelimited(bytes.Length) : ObjectBounds.Cut;
        }

        switch (first.Kind)
        {
            case PdfTokenKind.DictionaryStart or PdfTokenKind.ArrayStart:
                break;

            case PdfTokenKind.Integer:
                return DelimitInteger(ref lexer, bytes, endsData, first);

            case PdfTokenKind.Keyword when IsObjectEnd(first):
                // An empty object: the keyword ends it.
                return new ObjectBounds(BoundsKind.Value, first.Start, -1, -1, false);

            case PdfTokenKind.Unknown:
                return ObjectBounds.Undelimited(first.End);

            default:
                return IsRunaway(first) ? ObjectBounds.Runaway(first.End) : new ObjectBounds(BoundsKind.Value, first.End, -1, -1, false);
        }

        var topIsDictionary = first.Kind == PdfTokenKind.DictionaryStart;
        var depth = 1;
        var expectKey = true;
        var key = DictionaryKey.Other;
        var length = -1L;
        var lengthObject = -1L;
        var lengthToken = -1;
        var crossReference = false;
        var embedded = false;
        var count = 0;
        var lastIsInteger = false;
        var beforeIsInteger = false;
        var lastIntegerStart = 0;
        var pairStart = 0;
        var valueEnd = -1;

        while (valueEnd < 0)
        {
            switch (SkipGap(ref lexer, bytes, endsData))
            {
                case GapEnd.Cut:
                    return ObjectBounds.Cut;
                case GapEnd.Word:
                    return ObjectBounds.Undelimited(lexer.Position);
            }

            var token = lexer.Read();
            count++;

            if (token.Kind == PdfTokenKind.EndOfInput || (!endsData && token.End >= bytes.Length))
            {
                return endsData ? ObjectBounds.Undelimited(bytes.Length) : ObjectBounds.Cut;
            }

            if (IsRunaway(token))
            {
                return ObjectBounds.Runaway(token.End);
            }

            var inTopDictionary = depth == 1 && topIsDictionary;

            switch (token.Kind)
            {
                case PdfTokenKind.DictionaryStart or PdfTokenKind.ArrayStart:
                    depth++;
                    break;

                case PdfTokenKind.DictionaryEnd or PdfTokenKind.ArrayEnd:
                    depth--;
                    valueEnd = depth == 0 ? token.End : -1;
                    expectKey |= depth == 1;
                    break;

                case PdfTokenKind.Keyword when lastIsInteger && beforeIsInteger && token.IsKeyword("obj"u8):
                    // The next object's header, inside a container this one left open: it ends this one where it starts.
                    valueEnd = pairStart;
                    break;

                case PdfTokenKind.Keyword when IsObjectEnd(token):
                    return ObjectBounds.Undelimited(token.End);

                case PdfTokenKind.Keyword when inTopDictionary && lastIsInteger && beforeIsInteger && token.IsKeyword("R"u8):
                    // A reference: a /Length whose value it is, is indirect, held by the object it names. A pair no reference
                    // may name is none: a load reads the number as a direct length, and the rest as tokens it skips.
                    if (lengthToken == count - 2 && PackObject(length, new PdfLexer(bytes, lastIntegerStart).Read().Integer) is var named and >= 0)
                    {
                        lengthObject = named;
                        length = -1;
                    }

                    break;

                case PdfTokenKind.Name when inTopDictionary && expectKey:
                    key = token.Text.SequenceEqual("Length"u8) ? DictionaryKey.Length
                        : token.Text.SequenceEqual("Type"u8) ? DictionaryKey.Type
                        : DictionaryKey.Other;
                    expectKey = false;
                    break;

                case PdfTokenKind.Name when inTopDictionary:
                    crossReference |= key == DictionaryKey.Type && token.Text.SequenceEqual("XRef"u8);
                    embedded |= key == DictionaryKey.Type && token.Text.SequenceEqual("EmbeddedFile"u8);
                    expectKey = true;
                    break;

                case PdfTokenKind.Integer when inTopDictionary && !expectKey && key == DictionaryKey.Length:
                    length = token.Integer;
                    lengthToken = count;
                    expectKey = true;
                    break;

                case not PdfTokenKind.Unknown when inTopDictionary && !expectKey:
                    expectKey = true;
                    break;
            }

            var isInteger = token.Kind == PdfTokenKind.Integer;

            if (isInteger)
            {
                pairStart = lastIsInteger ? lastIntegerStart : token.Start;
                lastIntegerStart = token.Start;
            }

            beforeIsInteger = lastIsInteger;
            lastIsInteger = isInteger;
        }

        if (!topIsDictionary || !IsDictionaryEnd(bytes, valueEnd))
        {
            return new ObjectBounds(BoundsKind.Value, valueEnd, -1, -1, false);
        }

        // A dictionary that the stream keyword follows is a stream's, whose data starts past the end of line after it.
        lexer.Position = valueEnd;

        switch (ReadRegularToken(ref lexer, bytes, endsData, out var next))
        {
            case LookAhead.Cut:
                return ObjectBounds.Cut;
            case LookAhead.Token when next.IsKeyword("stream"u8):
                break;
            default:
                return new ObjectBounds(BoundsKind.Value, valueEnd, -1, -1, false);
        }

        lexer.SkipStreamEndOfLine();

        if (!endsData && lexer.Position >= bytes.Length)
        {
            return ObjectBounds.Cut;
        }

        return new ObjectBounds(BoundsKind.Stream, valueEnd, lexer.Position, length, crossReference, lengthObject, embedded);
    }

    /// <summary>
    /// Delimits a value that starts with the integer <paramref name="first"/>: the integer alone, a reference, or nothing,
    /// where it starts the next object's header — or may, the end of the data reached within the tokens after it: bytes
    /// a source gave short of may hold the rest of that header, which the scan cannot take, and whose start then bounds
    /// where its memo is whole (<see cref="ScanMemo.Builder.EndAt"/>).
    /// </summary>
    private static ObjectBounds DelimitInteger(ref PdfLexer lexer, ReadOnlySpan<byte> bytes, bool endsData, PdfToken first)
    {
        switch (ReadRegularToken(ref lexer, bytes, endsData, out var second))
        {
            case LookAhead.Cut:
                return ObjectBounds.Cut;

            case LookAhead.Token when second.Kind == PdfTokenKind.Integer:
                switch (ReadRegularToken(ref lexer, bytes, endsData, out var third))
                {
                    case LookAhead.Cut:
                        return ObjectBounds.Cut;
                    case LookAhead.Token when third.IsKeyword("R"u8):
                        return new ObjectBounds(BoundsKind.Value, third.End, -1, -1, false);
                    case LookAhead.Token when third.IsKeyword("obj"u8):
                        return new ObjectBounds(BoundsKind.Value, first.Start, -1, -1, false);
                }

                break;
        }

        return new ObjectBounds(BoundsKind.Value, lexer.Position >= bytes.Length ? first.Start : first.End, -1, -1, false);
    }

    /// <summary>
    /// Lexes the token after a value only where it can change where the value ends: a run of regular characters — an
    /// integer, <c>R</c>, <c>obj</c>, <c>stream</c> —, which no string, name or container is. A token a delimiter opens is
    /// left unlexed: a string after a value is not the value's, and lexing it for each header it holds would read it again
    /// and again.
    /// </summary>
    private static LookAhead ReadRegularToken(ref PdfLexer lexer, ReadOnlySpan<byte> bytes, bool endsData, out PdfToken token)
    {
        token = default;

        switch (SkipGap(ref lexer, bytes, endsData))
        {
            case GapEnd.Cut:
                return LookAhead.Cut;
            case GapEnd.Word:
                return LookAhead.Other;
        }

        if (lexer.Position >= bytes.Length)
        {
            return endsData ? LookAhead.Other : LookAhead.Cut;
        }

        if (!PdfCharacters.IsRegular(bytes[lexer.Position]))
        {
            return LookAhead.Other;
        }

        token = lexer.Read();
        return !endsData && token.End >= bytes.Length ? LookAhead.Cut : LookAhead.Token;
    }

    /// <summary>Determines whether <paramref name="token"/> is a keyword that ends an object or a stream, or starts one.</summary>
    private static bool IsObjectEnd(PdfToken token) =>
        token.IsKeyword("obj"u8) || token.IsKeyword("endobj"u8) || token.IsKeyword("stream"u8) || token.IsKeyword("endstream"u8);

    /// <summary>Determines whether the value that ends at <paramref name="end"/> in <paramref name="bytes"/> ends with <c>&gt;&gt;</c>.</summary>
    private static bool IsDictionaryEnd(ReadOnlySpan<byte> bytes, int end) =>
        end >= 2 && bytes[end - 1] == (byte)'>' && bytes[end - 2] == (byte)'>';

    /// <summary>
    /// Determines whether <paramref name="token"/> is a string that runs past its object's end, which then delimits nothing:
    /// one that holds the keyword <c>endobj</c> — a parenthesis some writers leave unescaped and unbalanced runs a string
    /// into the objects after it, as far as a later stray one closes it, which a load reads as one string too —, one that
    /// holds an object header at a line's start (<see cref="HoldsHeaderAtLineStart"/>), as the next object's header ends an
    /// array or a dictionary an object left open (#230) — a string a cut leaves open, an update appended after it, closes
    /// where the update's first object holds a stray parenthesis or a <c>&gt;</c>, in its binary data or at the end of its
    /// dictionary, before any <c>endobj</c> (#357) —, or one the end of the data leaves open.
    /// </summary>
    private static bool IsRunaway(PdfToken token) =>
        token.Kind is PdfTokenKind.LiteralString or PdfTokenKind.HexString &&
        (token.Text.Length != token.End - token.Start - 2 || HoldsKeyword(token.Text, StreamEnds.EndObjKeyword) || HoldsHeaderAtLineStart(token.Text));

    /// <summary>
    /// Determines whether <paramref name="text"/>, a string's, holds an object header at a line's start: past an end of line
    /// and the white space after it, a number, a generation and <c>obj</c>, read back from the keyword as the scan reads a
    /// header between objects (<see cref="ReadHeaderBackwards"/>), the string's first byte standing for the start of the data.
    /// </summary>
    /// <remarks>
    /// Only a string that holds an end of line is searched, from its first. Each walk back stops at the first byte that is
    /// none of a header's, the letters of the <c>obj</c> before it at the furthest, and the white space before a header's
    /// number, read back to its end of line, lies before no other header's number: the text is read a bounded number of
    /// times, and nothing is allocated.
    /// </remarks>
    private static bool HoldsHeaderAtLineStart(ReadOnlySpan<byte> text)
    {
        var from = text.IndexOfAny((byte)'\r', (byte)'\n');

        while (from >= 0 && text[from..].IndexOf(ObjKeyword) is var found and >= 0)
        {
            var keyword = from + found;

            if (ReadHeaderBackwards(text, keyword, startsData: true, signsBeforeUnknown: false, out _, out _, out var start, out _) == HeaderWalk.Header)
            {
                for (var index = start - 1; index >= 0 && PdfCharacters.IsWhitespace(text[index]); index--)
                {
                    if (text[index] is (byte)'\r' or (byte)'\n')
                    {
                        return true;
                    }
                }
            }

            from = keyword + ObjKeyword.Length;
        }

        return false;
    }

    /// <summary>
    /// Determines whether <paramref name="keyword"/> lies in <paramref name="bytes"/> as a word of its own, which no regular
    /// character before or after it makes part of a longer one.
    /// </summary>
    private static bool HoldsKeyword(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> keyword)
    {
        var from = 0;

        while (true)
        {
            var found = bytes[from..].IndexOf(keyword);

            if (found < 0)
            {
                return false;
            }

            var start = from + found;
            var end = start + keyword.Length;

            if ((start == 0 || !PdfCharacters.IsRegular(bytes[start - 1])) && (end == bytes.Length || !PdfCharacters.IsRegular(bytes[end])))
            {
                return true;
            }

            from = start + 1;
        }
    }

    /// <summary>Where the scan stands, between the pieces it reads.</summary>
    private struct ScanState
    {
        /// <summary>Where the next piece's search starts: the earlier of the two below.</summary>
        public long Resume;

        /// <summary>Where the search for the next <c>obj</c> keyword starts.</summary>
        public long ObjFrom;

        /// <summary>Where the search for the next <c>trailer</c> keyword starts.</summary>
        public long TrailerFrom;

        /// <summary>Where the search for the next <c>xref</c> keyword starts.</summary>
        public long XRefFrom;

        /// <summary>Where the search for the next <c>xref</c> keyword stands in the piece the scan reads.</summary>
        public int PieceXRefFrom;

        /// <summary>
        /// Where the next <c>xref</c> keyword lies in the piece the scan reads: -1 when none lies past where its search stands,
        /// -2 before the first search.
        /// </summary>
        /// <remarks>
        /// Kept here with <see cref="PieceXRefFrom"/> rather than in locals of the scan's loop: the compiler inlines less in a
        /// method the more locals it holds, and with these two, and <see cref="NoteXRefKeyword"/> inlined, it left out of the
        /// loop the lexer that reads back the line of a header whose tokens a comment parts
        /// (<see cref="HeaderNumbers.TakeLine"/>); the rebuild of a file of such lines ran about a tenth slower
        /// (<c>ObjectScanBenchmarks</c>). The method has grown since, and stays near that edge: the five temporaries a
        /// pattern and a tuple took in a statement it gained for the memo's kinds made its optimized compiles leave that
        /// lexer out again, the rebuild of those lines about an eighth slower and its scan for the memo about a fifth, until
        /// that statement was written without them; and the loop as the compiler of the 10.0.4xx SDK wrote it left the lexer
        /// out until <see cref="NoteTrailerKeyword"/> left the loop (#374). The check in <c>tests/AdCodicem.Pdf.InliningCheck</c>
        /// fails when an optimized compile leaves the lexer out.
        /// </remarks>
        public int PieceXRefAt;

        /// <summary>Where the sweep for comments and strings has reached.</summary>
        public long SweptTo;

        /// <summary>What the sweep stands in.</summary>
        public LineState Line;

        /// <summary>How many parentheses the string the sweep stands in has open.</summary>
        public int StringDepth;

        /// <summary>Where the sweep ahead, which tells the <c>xref</c> keywords, has reached (<see cref="IsHiddenAhead"/>).</summary>
        public long AheadTo;

        /// <summary>What the sweep ahead stands in.</summary>
        public LineState AheadLine;

        /// <summary>How many parentheses the string the sweep ahead stands in has open.</summary>
        public int AheadDepth;

        /// <summary>
        /// Where the sweep that judges the positions the scan's own sweep has passed has reached (<see cref="IsHiddenOnItsLine"/>):
        /// from where the last object the scan took ends, or where the bytes it reads as they give them end, and from the start
        /// of each line it searched back to, where it stands in tokens.
        /// </summary>
        public long BehindTo;

        /// <summary>What the sweep behind stands in.</summary>
        public LineState BehindLine;

        /// <summary>How many parentheses the string the sweep behind stands in has open.</summary>
        public int BehindDepth;

        /// <summary>
        /// Where the sweep that tells the memo's kinds past where a load ends a stream's data has reached
        /// (<see cref="KindAt"/>): from <see cref="KindUntil"/>, up to <see cref="RawUntil"/> or along the line that holds
        /// it; -1 before it starts.
        /// </summary>
        public long KindSweptTo;

        /// <summary>What the sweep for the memo's kinds stands in.</summary>
        public LineState KindLine;

        /// <summary>How many parentheses the string the sweep for the memo's kinds stands in has open.</summary>
        public int KindDepth;

        /// <summary>
        /// Where the sweep for the memo's kinds ahead, which tells the <c>xref</c> keywords, has reached: it starts where the
        /// sweep for the kinds stands, as <see cref="AheadTo"/> starts where <see cref="SweptTo"/> stands.
        /// </summary>
        public long KindAheadTo;

        /// <summary>What the sweep for the memo's kinds ahead stands in.</summary>
        public LineState KindAheadLine;

        /// <summary>How many parentheses the string the sweep for the memo's kinds ahead stands in has open.</summary>
        public int KindAheadDepth;

        /// <summary>
        /// Where the last header the sweep for the memo's kinds held as taken between objects starts, whose object, once
        /// passed, it passes as the scan's own sweep passes one; -1 for none.
        /// </summary>
        public long KindCleanAt;

        /// <summary>
        /// Where the last object the scan took ends, or where the data of a stream whose length it could not confirm starts:
        /// a load's lexer reads tokens anew from there, as from the start of the file.
        /// </summary>
        public long TokensFrom;

        /// <summary>
        /// Where the lexing of the last object the scan could not delimit stopped: a header before it is taken undelimited,
        /// so that no byte is lexed for one object after another.
        /// </summary>
        public long UndelimitedUntil;

        /// <summary>
        /// Where the bytes the scan reads as they give them, no comment nor string swept, end: the data of a stream whose
        /// length it could not confirm, at its first <c>endstream</c>, or at the end of the file where none follows
        /// (<see cref="FindEndStream"/>), whatever that length says; or a string that runs past its object's end. Only ever
        /// moved forward.
        /// </summary>
        public long RawUntil;

        /// <summary>
        /// Where the places the memo holds stop being counted as taken as the bytes give them
        /// (<see cref="ScannedPlaceKind.Raw"/>), past which it holds them as taken between objects where no comment nor
        /// string between objects holds them (<see cref="KindAt"/>): <see cref="RawUntil"/>, but where the bytes show that no
        /// <c>endstream</c> follows a length the scan cannot confirm, where a load with that length ends the stream's data
        /// before it — a direct one (<see cref="ConfirmStream"/>), or an indirect one whose object the scan read in the
        /// file's bytes (<see cref="EndDataWithLength"/>, <see cref="EndDataAtLengthObject"/>). The scan itself takes and
        /// hides by <see cref="RawUntil"/> alone, so that such a length, which may be another object's than the stream's,
        /// changes nothing of what it takes; a rebuild's scan, which keeps no memo, does not learn where a load ends the data
        /// (#361). Past <see cref="RawUntil"/> only where the length of an attached file's data ends it past there, an
        /// <c>endstream</c> or its object's end following (<see cref="EndAttachedData"/>, <see cref="ConfirmStream"/>);
        /// otherwise, where a load ends the data sets it below where
        /// <see cref="RawUntil"/> stands — a direct length's end raises it there where the scan passes the stream
        /// (<see cref="Passed"/>), never lowering it, and an indirect one's only lowers it.
        /// </summary>
        public long KindUntil;

        /// <summary>Where the last <c>endstream</c> the scan searched for lies, or -1 before any search.</summary>
        public long EndStreamAt;

        /// <summary>
        /// For a rebuild's scan, the furthest end it gave the data of an attached file whose length it could not confirm
        /// (<see cref="AttachedDataEnd"/>): the first <c>endstream</c>, from that data's first one on, that an end-of-file
        /// marker precedes, wherever it lies; the data's first <c>endstream</c> where none does; or the end of the file where
        /// the data has none. The rebuild merges no <c>trailer</c> keyword and no cross-reference stream the scan takes before
        /// there, which it takes past that data's start, whatever file they belong to (#354). 0 before any; only ever moved
        /// forward.
        /// </summary>
        public long AttachedUntil;

        /// <summary>
        /// How far the last search for where an attached file's data ends read (<see cref="AttachedDataEnd"/>): to the
        /// <c>endstream</c> it found, or to the end of the file; -1 before any search.
        /// </summary>
        public long AttachedSearchedTo;

        /// <summary>The <c>endstream</c> the last search for where an attached file's data ends found, or -1 for none.</summary>
        public long AttachedEnd;

        /// <summary>
        /// How many bytes the walks that tell where an attached file's data ends by its nesting read (<see cref="NestedFileEnd"/>),
        /// a read the source serves whole, one from the piece the scan holds as far as a walk tries it, which
        /// <see cref="LengthSearchReadBound"/> bounds.
        /// </summary>
        public long NestRead;

        /// <summary><see cref="TailStartXRefAt"/> before the scan reads the file's tail.</summary>
        public const long TailUnread = -2;

        /// <summary><see cref="TailStartXRefAt"/> where the source gave the file's tail shorter than asked.</summary>
        public const long TailUntold = long.MaxValue;

        /// <summary>
        /// Where the last <c>startxref</c> within the file's tail lies (<see cref="ReadTailStartXRef"/>): -1 for none,
        /// <see cref="TailUnread"/> before it is read, <see cref="TailUntold"/> where the source did not give the tail.
        /// </summary>
        public long TailStartXRefAt;

        /// <summary>The offset that follows <see cref="TailStartXRefAt"/>, or -1 where none does.</summary>
        public long TailStartXRefOffset;

        /// <summary>
        /// Where the last end of a revision starts that the search that found <see cref="EndStreamAt"/> crossed before it
        /// (<see cref="FindEndStream"/>), or -1 for none.
        /// </summary>
        public long EndStreamRevisionEnd;

        /// <summary>
        /// Where the line that holds <see cref="RawUntil"/> ends, its first end of line at or past there
        /// (<see cref="IsOnRawLine"/>); -1 until the search finds it.
        /// </summary>
        public long RawLineEnd;

        /// <summary>How far the search for <see cref="RawLineEnd"/> has read, finding no end of line.</summary>
        public long RawLineSearched;

        /// <summary>
        /// How many of the last values the scan passed it keeps (<see cref="Values"/>): a power of two. Not a guard
        /// (<see cref="ConfirmIndirectLength"/>): a length object more values back leaves the stream read as before.
        /// </summary>
        public const int ValueCount = 8;

        /// <summary>
        /// Where the headers of the last <see cref="ValueCount"/> objects the scan passed that are values, not streams, start,
        /// each at its count among the values passed, from 0, modulo <see cref="ValueCount"/> (<see cref="ValuesPassed"/>):
        /// where a stream's indirect <c>/Length</c> may name an object a writer put a few objects before it
        /// (<see cref="EndDataAtLengthObject"/>).
        /// </summary>
        public LastValues Values;

        /// <summary>How many values, not streams, the scan passed.</summary>
        public long ValuesPassed;

        /// <summary>
        /// How many values the scan had passed where it last noted a <c>trailer</c> keyword or passed a cross-reference
        /// stream: no stream's indirect length is read from the values before (<see cref="TryReadLastValue"/>).
        /// </summary>
        public long ValuesFloor;

        /// <summary>
        /// The object that holds the indirect <c>/Length</c> of the stream whose data the scan reads as the bytes give them,
        /// where no stretch whose places the memo counts as taken in data reaches past the data's start
        /// (<see cref="KindUntil"/>, <see cref="ConfirmStream"/>), or where that data starts in the data of the stream the
        /// scan awaits, but an attached file's (<see cref="PendingFrom"/>), until the scan meets the first header or
        /// <c>trailer</c> keyword past that start (<see cref="EndDataAtLengthObject"/>); -1 otherwise.
        /// </summary>
        public long LengthObject;

        /// <summary>
        /// The object that holds the indirect <c>/Length</c> of the stream the scan awaits it for past that first header or
        /// keyword (<see cref="PendingFrom"/>); -1 for none.
        /// </summary>
        public long PendingObject;

        /// <summary>Where the data of the stream the scan awaits the length's object of starts; -1 for none.</summary>
        public long PendingFrom;

        /// <summary>
        /// Whether the stream the scan awaits the length's object of holds an attached file (<see cref="StartsAttachedFile"/>),
        /// whose places stay held as taken in it but where that object shows where its data ends (<see cref="EndAttachedData"/>).
        /// </summary>
        public bool PendingAttached;

        /// <summary>Whether the stream whose length's object <see cref="LengthObject"/> names holds an attached file.</summary>
        public bool LengthAttached;

        /// <summary>
        /// Where what the scan read as the data of the stream it awaits the length's object of stops being that stream's:
        /// the first <c>endstream</c> past the data's start, or where the data of a stream it meets there starts, or where
        /// the object before one it meets there whose string runs past its object's end ends.
        /// </summary>
        public long PendingUntil;

        /// <summary>
        /// One byte past where the last place starts that the scan took past <see cref="PendingUntil"/>, on the line that
        /// holds it, while it awaits the length's object of a stream whose first <c>endstream</c> starts there
        /// (<see cref="KindAt"/>); -1 for none. The scan learning, past them, where a load ends that data before there,
        /// those places are swept from that end with the places in the data (<see cref="EndDataWithLength"/>,
        /// <see cref="EndAwaitedData"/>, <see cref="EndAttachedData"/>) — but for an attached file's data whose wait ends
        /// without its length, which leaves them as they are. An object whose string runs past its end, which the scan
        /// reads anew for from before that line, leaves them held as taken in the data, no sweep reaching them
        /// (<see cref="Passed"/>).
        /// </summary>
        public long PendingLineTo;

        /// <summary>
        /// Whether the scan read the data of a stream as an intact stream's for its reads past direct lengths at their bound
        /// (<see cref="ReachScanReadBound"/>): the guard is reported once a scan.
        /// </summary>
        public bool ReadsBounded;

        /// <summary>Receives what a scan for a memo takes; null for a rebuild's scan.</summary>
        public ScanMemo.Builder? Memo;

        /// <summary>Receives where the trailers the scan meets lie (<see cref="FirstKeyword"/>).</summary>
        public ScannedTrailers Trailers;

        public ScanState(ScanMemo.Builder? memo, ScannedTrailers trailers)
        {
            EndStreamAt = LengthObject = PendingObject = PendingFrom = PendingLineTo = KindSweptTo = KindAheadTo = KindCleanAt = RawLineEnd = -1;
            AttachedSearchedTo = AttachedEnd = -1;
            TailStartXRefAt = TailUnread;
            EndStreamRevisionEnd = -1;
            Memo = memo;
            Trailers = trailers;
        }

        /// <summary>
        /// Starts the searches of the piece that starts at <paramref name="windowStart"/> and holds <paramref name="length"/>
        /// of the <paramref name="asked"/> bytes the scan asked for: the search for <c>xref</c> keywords from where it stands;
        /// and the memo learns where a piece shorter than asked ends (<see cref="ScanMemo.Builder.ReadPiece"/>).
        /// </summary>
        public void StartPiece(long windowStart, int length, int asked)
        {
            PieceXRefFrom = (int)(XRefFrom - windowStart);
            PieceXRefAt = -2;
            Memo?.ReadPiece(length < asked ? windowStart + length : long.MaxValue);
        }

        /// <summary>
        /// Takes in the extent of an object the scan took, and says whether the scan goes on past it: where its value or data
        /// ends, where its data starts when its length is not confirmed, the comments before it unread.
        /// </summary>
        /// <param name="extent">What the delimiting of the object found.</param>
        /// <param name="intact">Whether the data of a stream whose length is not confirmed is read as an intact stream's, up
        /// to its first <c>endstream</c>, nothing taken there, rather than as the bytes give it (#361).</param>
        /// <param name="reader">The reader, which searches the data of a stream whose length is not confirmed.</param>
        /// <param name="span">The window the scan holds.</param>
        /// <param name="windowStart">Where the window starts in the file.</param>
        public bool Passed(ObjectExtent extent, bool intact, PdfFileReader reader, ReadOnlySpan<byte> span, long windowStart)
        {
            switch (extent.Kind)
            {
                case ExtentKind.Value or ExtentKind.Stream:
                    ObjFrom = TrailerFrom = XRefFrom = SweptTo = TokensFrom = extent.End;
                    Line = LineState.Tokens;
                    return true;

                case ExtentKind.RunawayString:
                    // The objects a runaway string runs into are the file's: neither the string nor one it opens on its line
                    // hides them, and what they hold is not the data of a stream whose length's object the scan awaits. The
                    // places noted past that data's first endstream on its line lie before them, and stay to be told from
                    // where a load ends the data; but where the scan reads anew for that object from before that line, the
                    // sweep that tells them stops short of them, and they are held as taken in the data (#392).
                    if (TokensFrom < PendingUntil)
                    {
                        if (PendingFrom >= 0 && PendingLineTo > PendingUntil)
                        {
                            Memo!.TakeRaw(PendingUntil, PendingLineTo);
                        }

                        (PendingUntil, PendingLineTo) = (TokensFrom, -1);
                    }

                    RawUntil = Math.Max(RawUntil, extent.End);
                    KindUntil = Math.Max(KindUntil, extent.End);
                    (RawLineEnd, RawLineSearched) = (-1, RawUntil);
                    SweptTo = Math.Max(SweptTo, RawUntil);
                    Line = LineState.Tokens;
                    return false;

                case ExtentKind.UnconfirmedStream:
                    var buffered = extent.DataStart >= windowStart && extent.DataStart - windowStart < span.Length
                        ? span[(int)(extent.DataStart - windowStart)..]
                        : [];
                    // Where a load ends the data lies before its first endstream, but where the load's search reads end short
                    // of that keyword whole, at a source whose end moves, the scan's piece holds it (#52).
                    var end = reader.FindEndStream(extent.DataStart, buffered, ref this);

                    if (intact)
                    {
                        // No length's object is awaited for data the scan does not read, nor the memo's kinds turned in it. The
                        // end lies at the file's length at most, which a source may give as the most a position can name.
                        LengthObject = -1;
                        ObjFrom = TrailerFrom = XRefFrom = SweptTo = TokensFrom = reader._source.Length - end <= StreamEnds.EndStreamKeyword.Length
                            ? reader._source.Length
                            : end + StreamEnds.EndStreamKeyword.Length;
                        Line = LineState.Tokens;
                        return true;
                    }

                    RawUntil = Math.Max(RawUntil, end);
                    KindUntil = Math.Max(KindUntil, extent.End < 0 ? end : extent.Attached ? extent.End : Math.Min(extent.End, end));

                    if (extent.Attached && Memo is null)
                    {
                        AttachedUntil = Math.Max(AttachedUntil, reader.AttachedDataEnd(extent.DataStart, end, span, windowStart, ref this));
                    }

                    (RawLineEnd, RawLineSearched) = (-1, RawUntil);
                    ObjFrom = TrailerFrom = XRefFrom = TokensFrom = extent.DataStart;
                    SweptTo = Math.Max(SweptTo, RawUntil);
                    Line = LineState.Tokens;
                    return true;

                default:
                    return false;
            }
        }
    }

    /// <summary>
    /// Gives where the first <c>endstream</c> at or after <paramref name="from"/> starts, or the file's length when none
    /// does; <see cref="ScanState.EndStreamAt"/> keeps the last found, which later calls, made from further on, reuse while
    /// it lies past where they start: each byte is searched once. The bytes the scan holds are searched first, then the
    /// file, in reads that grow from <see cref="XRefWindow"/> to <see cref="ScanChunkSize"/>, each twice the one before, so
    /// that a search reads about twice the bytes it crosses. The bytes it crosses before that <c>endstream</c> are searched
    /// for the end of a revision too, the last kept (<see cref="ScanState.EndStreamRevisionEnd"/>), for the search for an
    /// indirect length's object, which data that holds one does not reach past (<see cref="ConfirmIndirectLength"/>).
    /// </summary>
    /// <param name="from">Where the search starts in the file.</param>
    /// <param name="buffered">The bytes from <paramref name="from"/> the scan holds.</param>
    /// <param name="scan">Where the scan stands.</param>
    private long FindEndStream(long from, ReadOnlySpan<byte> buffered, ref ScanState scan)
    {
        if (scan.EndStreamAt >= from)
        {
            return scan.EndStreamAt;
        }

        scan.EndStreamRevisionEnd = -1;
        var found = buffered.IndexOf(StreamEnds.EndStreamKeyword);
        NoteRevisionEnds(buffered, found >= 0 ? found : buffered.Length, from, ref scan);

        if (found >= 0)
        {
            return scan.EndStreamAt = from + found;
        }

        var position = from + Math.Max(0, buffered.Length - (StreamEnds.EndStreamKeyword.Length - 1));
        var size = XRefWindow;

        while (position < _source.Length)
        {
            var asked = (int)Math.Min(size, _source.Length - position);
            using var window = _source.GetWindow(position, asked);
            var bytes = window.Memory.Span;
            found = bytes.IndexOf(StreamEnds.EndStreamKeyword);
            NoteRevisionEnds(bytes, found >= 0 ? found : bytes.Length, position, ref scan);

            if (found >= 0)
            {
                return scan.EndStreamAt = position + found;
            }

            if (window.Length < asked || position + window.Length >= _source.Length)
            {
                break;
            }

            position += window.Length - (StreamEnds.EndStreamKeyword.Length - 1);
            size = Math.Min(2 * size, ScanChunkSize);
        }

        return scan.EndStreamAt = _source.Length;
    }

    /// <summary>
    /// Notes in <see cref="ScanState.EndStreamRevisionEnd"/> where the last end-of-file marker in the first
    /// <paramref name="end"/> bytes of <paramref name="bytes"/>, read at <paramref name="position"/>, that ends a revision
    /// (<see cref="EndsRevision"/>) starts: the bytes the search for an <c>endstream</c> crosses (<see cref="FindEndStream"/>),
    /// each read of which repeats more of the one before than a marker holds. The markers are tried from the last back,
    /// up to the first that ends a revision: those that end none lie within the bytes before an <c>endstream</c> that a
    /// marker's test reads, which the search crosses only up to its first.
    /// </summary>
    private void NoteRevisionEnds(ReadOnlySpan<byte> bytes, int end, long position, ref ScanState scan)
    {
        for (var to = end; bytes[..to].LastIndexOf(EndOfFileMarker) is var found and >= 0; to = found)
        {
            if (EndsRevision(bytes, found, position, counted: false))
            {
                scan.EndStreamRevisionEnd = position + found;
                return;
            }
        }
    }

    /// <summary>Where the headers of the last values the scan passed start (<see cref="ScanState.Values"/>).</summary>
    [InlineArray(ScanState.ValueCount)]
    private struct LastValues
    {
        private long _first;
    }

    /// <summary>What a scan's delimiting of an object found (<see cref="DelimitObject"/>).</summary>
    /// <param name="Kind">How far the object was delimited.</param>
    /// <param name="End">Where the object's value or data ends in the file: past the value, past <c>endstream</c>, or, for a
    /// stream whose length is not confirmed, where a load ends its data as far as the file's bytes tell, a header it ends
    /// at counted in it (<see cref="DataEndWithoutEndStream"/>) — an attached file's, where its direct length does, its
    /// object's end following (<see cref="EndsObjectAt"/>) —, -1 where they do not: where the memo's places turn from taken in the data to taken
    /// between objects, the scan reading that data up to its first <c>endstream</c> whatever this says.</param>
    /// <param name="DataStart">Where a stream's data starts in the file; -1 for another value.</param>
    /// <param name="CrossReferenceStream">Whether the object is a stream whose dictionary gives <c>/Type /XRef</c>.</param>
    /// <param name="Attached">Whether the stream holds an attached file whose length <paramref name="End"/> gives: the memo
    /// holds its places as taken in the data up to there, past its first <c>endstream</c> too.</param>
    private readonly record struct ObjectExtent(ExtentKind Kind, long End, long DataStart, bool CrossReferenceStream, bool Attached = false);

    /// <summary>How far a scan delimited an object.</summary>
    private enum ExtentKind
    {
        /// <summary>Not delimited: its header or value is not one a load reads, or runs past what a load reads.</summary>
        Unknown,

        /// <summary>A value, not a stream, read to its end.</summary>
        Value,

        /// <summary>
        /// A stream whose length an <c>endstream</c> confirms: its direct <c>/Length</c>, or the one the object of its
        /// indirect one gives (<see cref="ConfirmIndirectLength"/>).
        /// </summary>
        Stream,

        /// <summary>A stream whose length the scan cannot confirm.</summary>
        UnconfirmedStream,

        /// <summary>
        /// Not delimited: a string its value holds runs past its object's end, and what the string holds is read as the bytes
        /// give it, no comment nor string swept there.
        /// </summary>
        RunawayString,
    }

    /// <summary>What the lexing of an object at the start of some bytes found (<see cref="DelimitWithin"/>).</summary>
    /// <param name="Kind">What the bytes held.</param>
    /// <param name="End">Where the value ends, in the bytes; for no header and value a load reads, where their lexing stopped.</param>
    /// <param name="DataStart">Where a stream's data starts, in the bytes.</param>
    /// <param name="Length">A stream's direct <c>/Length</c>, or -1.</param>
    /// <param name="CrossReferenceStream">Whether the dictionary gives <c>/Type /XRef</c>.</param>
    /// <param name="LengthObject">The object an indirect <c>/Length</c> names (<see cref="PackObject"/>), or -1.</param>
    /// <param name="EmbeddedFile">Whether the dictionary gives <c>/Type /EmbeddedFile</c>: the stream holds an attached file.</param>
    private readonly record struct ObjectBounds(
        BoundsKind Kind, int End, int DataStart, long Length, bool CrossReferenceStream, long LengthObject = -1, bool EmbeddedFile = false)
    {
        /// <summary>Gets bounds that say the bytes end before the value does.</summary>
        public static ObjectBounds Cut => new(BoundsKind.Cut, -1, -1, -1, false);

        /// <summary>Gives bounds that say the bytes hold no header and value a load reads, lexed as far as <paramref name="reached"/>.</summary>
        public static ObjectBounds Undelimited(int reached) => new(BoundsKind.None, reached, -1, -1, false);

        /// <summary>Gives bounds that say the value holds a string that runs past its object's end, to <paramref name="end"/>.</summary>
        public static ObjectBounds Runaway(int end) => new(BoundsKind.Runaway, end, -1, -1, false);
    }

    /// <summary>What the lexing of an object found.</summary>
    private enum BoundsKind
    {
        /// <summary>No header and value a load reads.</summary>
        None,

        /// <summary>The bytes end before the value does.</summary>
        Cut,

        /// <summary>A value, not a stream.</summary>
        Value,

        /// <summary>A stream's dictionary and where its data starts.</summary>
        Stream,

        /// <summary>A value that holds a string running past its object's end (<see cref="IsRunaway"/>).</summary>
        Runaway,
    }

    /// <summary>
    /// Skips the white space and comments before the next token, as a load's lexer does, but stops at a comment that holds
    /// the word <c>obj</c>, leaving the position on its <c>%</c>: a header a comment holds, which the scan may take, is
    /// then lexed from its own header rather than for each object before it whose lexing would cross it. An <c>obj</c>
    /// that reaches the end of bytes that do not end the data (<paramref name="endsData"/>) may run on into a longer word:
    /// the bytes are cut there, for the caller to read on, wherever a piece or a window ends (#358).
    /// </summary>
    /// <returns>Where the skip ended: before a token, at a comment that holds the word, or where the bytes are cut.</returns>
    private static GapEnd SkipGap(ref PdfLexer lexer, ReadOnlySpan<byte> bytes, bool endsData)
    {
        var at = lexer.Position;

        while (at < bytes.Length)
        {
            if (PdfCharacters.IsWhitespace(bytes[at]))
            {
                at++;
                continue;
            }

            if (bytes[at] != (byte)'%')
            {
                break;
            }

            var comment = at++;

            // A comment runs to the end of its line, read up to it, or up to the word, whichever comes first.
            while (at < bytes.Length)
            {
                var found = bytes[at..].IndexOfAny(CommentStops);

                if (found < 0)
                {
                    at = bytes.Length;
                    break;
                }

                at += found;

                if (bytes[at] != (byte)'o')
                {
                    break;
                }

                if (bytes[at..].StartsWith(ObjKeyword) && !PdfCharacters.IsRegular(bytes[at - 1]))
                {
                    if (at + ObjKeyword.Length == bytes.Length && !endsData)
                    {
                        return GapEnd.Cut;
                    }

                    if (at + ObjKeyword.Length == bytes.Length || !PdfCharacters.IsRegular(bytes[at + ObjKeyword.Length]))
                    {
                        lexer.Position = comment;
                        return GapEnd.Word;
                    }
                }

                at++;
            }
        }

        lexer.Position = at;
        return GapEnd.Token;
    }

    /// <summary>The bytes a comment's reading stops at: its end of line, and the first letter of <c>obj</c>.</summary>
    private static ReadOnlySpan<byte> CommentStops => "\r\no"u8;

    /// <summary>Where a skip of white space and comments ended (<see cref="SkipGap"/>).</summary>
    private enum GapEnd
    {
        /// <summary>Before the next token, or at the end of the bytes.</summary>
        Token,

        /// <summary>At a comment that holds the word <c>obj</c>.</summary>
        Word,

        /// <summary>At an <c>obj</c> in a comment that reaches the end of bytes that do not end the data.</summary>
        Cut,
    }

    /// <summary>What the token after a value is, as far as it can change where the value ends (<see cref="ReadRegularToken"/>).</summary>
    private enum LookAhead
    {
        /// <summary>A token a delimiter opens, or none before the end of the data.</summary>
        Other,

        /// <summary>The bytes end before the token does.</summary>
        Cut,

        /// <summary>A run of regular characters, lexed.</summary>
        Token,
    }

    /// <summary>What a sweep of the bytes between objects stands in (<see cref="SweepLine"/>).</summary>
    private enum LineState
    {
        /// <summary>Tokens: a header or a keyword that starts here is read.</summary>
        Tokens,

        /// <summary>A comment, to the end of its line.</summary>
        Comment,

        /// <summary>A string, to its closing parenthesis or the end of its line.</summary>
        String,
    }

    /// <summary>The keys of a stream's dictionary the scan reads.</summary>
    private enum DictionaryKey
    {
        /// <summary>Another key.</summary>
        Other,

        /// <summary><c>/Length</c>.</summary>
        Length,

        /// <summary><c>/Type</c>.</summary>
        Type,
    }
}
