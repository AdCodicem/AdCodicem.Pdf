namespace AdCodicem.Pdf.IO;

/// <summary>
/// The rules that say where a stream's data ends, read over bytes: whether <c>endstream</c> follows the data, where the
/// first one after its start lies, and whether an <c>endobj</c> ends the object. The parser applies them to the bytes it
/// holds, and the reader to the file past them (<see cref="IPdfStreamDataProvider"/>), so that a stream reads the same
/// wherever its window ends (#174).
/// </summary>
internal static class StreamEnds
{
    /// <summary>The keyword that ends a stream's data.</summary>
    public static ReadOnlySpan<byte> EndStreamKeyword => "endstream"u8;

    /// <summary>The keyword that ends an object.</summary>
    public static ReadOnlySpan<byte> EndObjKeyword => "endobj"u8;

    /// <summary>
    /// Gives where the first byte at or after <paramref name="index"/>, where a stream's declared length ends, lies that is
    /// neither white space nor part of a comment, or the length of <paramref name="bytes"/> when they run to its end. ISO
    /// 32000-1 (7.2.3) makes a comment outside a string or a stream's data count as white space; one counts here only after
    /// white space, since a <c>%</c> right where the length ends is the data's, a length too short, and the rest of its line
    /// the rest of the data.
    /// </summary>
    public static int SkipGap(ReadOnlySpan<byte> bytes, int index)
    {
        if (index < bytes.Length && bytes[index] == (byte)'%')
        {
            return index;
        }

        var lexer = new PdfLexer(bytes, index);
        lexer.SkipWhitespaceAndComments();
        return lexer.Position;
    }

    /// <summary>
    /// Reads, at the start of <paramref name="bytes"/>, whether <c>endstream</c> follows a stream's data — after white
    /// space and comments, as many as there are (#174), a comment only after white space (<see cref="SkipGap"/>) — and what
    /// follows the keyword: <c>endobj</c>, another token, or nothing the bytes show.
    /// </summary>
    /// <param name="bytes">The bytes after the data.</param>
    /// <param name="reachesEndOfFile">Whether the bytes end where the file does, which then follows what they hold.</param>
    public static StreamEnd ReadEnd(ReadOnlySpan<byte> bytes, bool reachesEndOfFile)
    {
        var at = SkipGap(bytes, 0);
        var lexer = new PdfLexer(bytes, at);
        var rest = bytes[at..];

        if (!rest.StartsWith(EndStreamKeyword))
        {
            // White space, a comment or the start of the keyword that runs to the end of the bytes may lead to it past them.
            return !reachesEndOfFile && EndStreamKeyword.StartsWith(rest) ? StreamEnd.Undecided : StreamEnd.None;
        }

        // Read as the parser reads what follows a stream: "endstreamx" is no keyword, and is what follows the data.
        var keyword = lexer.Read();

        if (keyword.End >= bytes.Length && !reachesEndOfFile)
        {
            return StreamEnd.Undecided;
        }

        if (!keyword.IsKeyword(EndStreamKeyword))
        {
            return new StreamEnd(StreamEndKind.EndStream, EndObjState.Absent, keyword.End);
        }

        var next = lexer.Read();

        if (!reachesEndOfFile && (next.Kind == PdfTokenKind.EndOfInput || next.End >= bytes.Length))
        {
            return new StreamEnd(StreamEndKind.EndStream, EndObjState.Unseen, keyword.End);
        }

        return new StreamEnd(
            StreamEndKind.EndStream, next.IsKeyword(EndObjKeyword) ? EndObjState.Present : EndObjState.Absent, keyword.End);
    }

    /// <summary>
    /// Determines whether <c>endobj</c>, a whole keyword, starts at <paramref name="index"/>, where a stream's declared length
    /// ends, once white space and comments are skipped (<see cref="SkipGap"/>); null when they, or the keyword, run to the
    /// end of <paramref name="bytes"/>, which do not end the file.
    /// </summary>
    public static bool? IsEndObjAt(ReadOnlySpan<byte> bytes, int index, bool reachesEndOfFile)
    {
        var at = SkipGap(bytes, index);
        var rest = bytes[at..];

        if (rest.Length <= EndObjKeyword.Length)
        {
            if (!reachesEndOfFile && EndObjKeyword.StartsWith(rest))
            {
                return null;
            }

            return rest.SequenceEqual(EndObjKeyword);
        }

        return rest.StartsWith(EndObjKeyword) && !PdfCharacters.IsRegular(rest[EndObjKeyword.Length]);
    }

    /// <summary>
    /// The most bytes the line that is left of an <c>endstream</c> keyword damaged in place may hold
    /// (<see cref="IsDamagedEndStream"/>): the keyword's nine, and <see cref="MostDamagedRun"/> that the damage inserted.
    /// </summary>
    /// <remarks>
    /// Not a guard (ADR 34): only a stream that no <c>endstream</c> follows is read for it, which no valid file holds (ISO
    /// 32000-1, 7.3.8.1). Damage in place inserts a few bytes into the keyword, deletes some or writes over them; a longer
    /// line is more likely data that a declared length too short leaves out, which the bound keeps from losing more than a
    /// line that long. It bounds the one read that looks at the line, too (<see cref="DamagedEndStreamRead"/>).
    /// </remarks>
    public const int MostDamagedEndStream = 9 + MostDamagedRun;

    /// <summary>
    /// The most bytes that damage in place may leave between what is left of the start of an <c>endstream</c> keyword and
    /// what is left of its end (<see cref="IsDamagedEndStream"/>).
    /// </summary>
    /// <remarks>Not a guard (ADR 34), for the reason <see cref="MostDamagedEndStream"/> gives.</remarks>
    public const int MostDamagedRun = 64;

    /// <summary>
    /// The fewest bytes of an <c>endstream</c> keyword that what is left of its start and of its end keep together, where
    /// damage in place left them (<see cref="IsDamagedEndStream"/>): fewer are as likely the end of a line of data.
    /// </summary>
    /// <remarks>Not a guard (ADR 34), for the reason <see cref="MostDamagedEndStream"/> gives.</remarks>
    public const int FewestDamagedKeywordBytes = 4;

    /// <summary>
    /// The most bytes <see cref="IsDamagedEndStream"/> reads: the line <see cref="MostDamagedEndStream"/> bounds, the
    /// carriage return and line feed before it, and the end of line after it.
    /// </summary>
    public const int DamagedEndStreamRead = MostDamagedEndStream + 3;

    /// <summary>
    /// Determines whether <paramref name="between"/>, the bytes from where a stream's declared length ends through the first
    /// past where its object's <c>endobj</c> ends the data, hold what is left of an <c>endstream</c> keyword damaged in place:
    /// an end of line, or none where the declared length counts the one before the keyword; then a line of no more than
    /// <see cref="MostDamagedEndStream"/> bytes, none an end of line, that starts with the keyword's first bytes, or none, ends
    /// with its last bytes, or none, these together <see cref="FewestDamagedKeywordBytes"/> of its bytes at least, and holds
    /// no more than <see cref="MostDamagedRun"/> others between them; and last the end of line before <c>endobj</c>.
    /// </summary>
    /// <remarks>
    /// Bytes inserted into the keyword, deleted from it or written over it leave its first bytes, its last bytes or both, and
    /// what the damage put between them; a keyword of which only bytes in its middle are left is not recognized.
    /// </remarks>
    public static bool IsDamagedEndStream(ReadOnlySpan<byte> between)
    {
        var at = between.Length > 0 && between[0] == (byte)'\r' ? 1 : 0;

        if (at < between.Length && between[at] == (byte)'\n')
        {
            at++;
        }

        if (between.Length - at - 1 is < FewestDamagedKeywordBytes or > MostDamagedEndStream ||
            between[^1] is not ((byte)'\r' or (byte)'\n'))
        {
            return false;
        }

        var line = between[at..^1];

        if (line.IndexOfAny((byte)'\r', (byte)'\n') >= 0)
        {
            return false;
        }

        // The keyword's first bytes and its last are each taken as far as they run, with no byte of the line in both.
        var keyword = EndStreamKeyword;
        var first = line.CommonPrefixLength(keyword);
        var last = 0;

        while (last < keyword.Length && first + last < line.Length && line[^(last + 1)] == keyword[^(last + 1)])
        {
            last++;
        }

        return first + last >= FewestDamagedKeywordBytes && line.Length - first - last <= MostDamagedRun;
    }

    /// <summary>
    /// Gives where the data of a stream ends whose search for <c>endstream</c> found none before it stopped, at
    /// <paramref name="stop"/> (#174), and says what ends it (<paramref name="kind"/>): the declared length, where it ends at
    /// the stop or before and the object's <c>endobj</c> follows it; else the declared length, where it ends at the stop or
    /// before and what parts it from the object's <c>endobj</c> is what is left of an <c>endstream</c> keyword damaged in
    /// place (<see cref="IsDamagedEndStream"/>); else the object's <c>endobj</c>, where only white space and comments part it
    /// from the stop; else the declared length, where it ends at
    /// the stop or before; and <paramref name="dataStop"/> otherwise. Where the search did not run as far as it stops,
    /// neither <c>endobj</c> is known: the declared length where it ends at the stop or before, <paramref name="dataStop"/>
    /// otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A load and the rebuild's scan both choose with it, each passing its own stop: a load the next object, which the index
    /// as written or the bytes place, or the end of the data, and the row that places it where the search stopped past
    /// white space at the row (<see cref="StreamEndSearch.DataStop"/>); the scan, which reads no index, the first header the
    /// bytes hold, counted in the data a byte past its start where a length runs past it, or the end of the file, for both.
    /// </para>
    /// <para>
    /// A writer ends a stream's data with an end of line before <c>endstream</c>: bytes inserted into the keyword, deleted
    /// from it or written over it leave a line no search finds, between a declared length that is right and the object's
    /// <c>endobj</c>, which would otherwise take the line in as data.
    /// </para>
    /// </remarks>
    /// <param name="declaredEnd">Where the declared length ends, or a negative value for none; <see cref="long.MaxValue"/> as well.</param>
    /// <param name="stop">Where the search stopped.</param>
    /// <param name="dataStop">Where the data ends that no declared length fits: <paramref name="stop"/> or before it.</param>
    /// <param name="objectEnd">
    /// Where the object's <c>endobj</c> ends the data, the end-of-line before it left out, which only white space and
    /// comments part from <paramref name="stop"/>; a negative value for none.
    /// </param>
    /// <param name="endObjAfterDeclared">
    /// Whether an <c>endobj</c> follows the declared length, white space and comments between; it counts only where the length
    /// ends at <paramref name="stop"/> or before.
    /// </param>
    /// <param name="damagedEndStream">
    /// Whether what lies between the declared length and <paramref name="objectEnd"/> is what is left of a damaged
    /// <c>endstream</c> keyword (<see cref="IsDamagedEndStream"/>); it counts only where the length ends at
    /// <paramref name="stop"/> or before.
    /// </param>
    /// <param name="searched">Whether the search ran as far as it stops, which says what the object's <c>endobj</c> does.</param>
    /// <param name="kind">What ends the data.</param>
    public static long EndWithoutEndStream(
        long declaredEnd,
        long stop,
        long dataStop,
        long objectEnd,
        bool endObjAfterDeclared,
        bool damagedEndStream,
        bool searched,
        out LostEndStreamEnd kind)
    {
        var fits = declaredEnd >= 0 && declaredEnd <= stop;

        kind = searched && fits && endObjAfterDeclared ? LostEndStreamEnd.DeclaredBeforeEndObj
            : searched && fits && damagedEndStream ? LostEndStreamEnd.Declared
            : searched && objectEnd >= 0 ? LostEndStreamEnd.EndObj
            : fits ? LostEndStreamEnd.Declared
            : LostEndStreamEnd.Stop;

        return kind switch
        {
            LostEndStreamEnd.EndObj => objectEnd,
            LostEndStreamEnd.Stop => dataStop,
            _ => declaredEnd,
        };
    }

    /// <summary>
    /// Searches one read of a search for <c>endstream</c> — the parser's bytes, or a window of the file — for the first
    /// <c>endstream</c>, and for the first object header before it: returns where the data ends in the file, the
    /// end-of-line before the keyword left out, or -1 when the read holds no <c>endstream</c>, a header comes first, whose
    /// start in the file is then <paramref name="header"/>, -1 otherwise, or the keyword waits for the reads after it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The overlap between reads puts the end-of-line before a keyword first seen in a read inside it, unless the keyword
    /// starts the data or the read before was a window of the file that held no more bytes than the overlap, which only a
    /// source that gives fewer bytes than asked may lend before the end of the file (#52). A cross-reference stream whose
    /// <c>/Length</c> the chain could not read is searched as <paramref name="deferred"/>: its rows may spell a header,
    /// and may end in a carriage return, so neither stops nor trims it (#220).
    /// </para>
    /// <para>
    /// A keyword inside a comment, on a line whose tokens may begin a header, may lie between the tokens of a header that
    /// ends past it (#261): it ends the data only once what follows its line says no header that starts before it ends
    /// there, which may take the reads after this one (<see cref="PendingEndStream"/>). While it waits, the search reads on
    /// as for a read that holds no keyword, and each read after it goes on deciding it.
    /// </para>
    /// </remarks>
    /// <param name="text">The bytes read, after what the reads before carry into them.</param>
    /// <param name="endsRange">Whether they end where the search does: at the next object the index places, or the end of the file.</param>
    /// <param name="deferred">Whether the stream's <c>/Length</c> is one the chain could not read, which is no fault.</param>
    /// <param name="pending">The keyword found in a comment that waits for the reads after it, the search's own from its first read.</param>
    /// <param name="header">Where the header that stopped the search starts in the file, or -1.</param>
    public static long SearchStretch(in HeaderText text, bool endsRange, bool deferred, ref PendingEndStream pending, out long header)
    {
        if (pending.IsPending)
        {
            return pending.Decide(text, endsRange, out header);
        }

        var span = text.Bytes;
        var keyword = span.IndexOf(EndStreamKeyword);
        header = deferred ? -1 : text.FindHeader(keyword >= 0 ? keyword : span.Length, endsRange);

        if (keyword < 0 || header >= 0)
        {
            return -1;
        }

        var end = keyword;

        if (end > 0 && span[end - 1] == (byte)'\n')
        {
            end--;
        }

        if (!deferred && end > 0 && span[end - 1] == (byte)'\r')
        {
            end--;
        }

        if (deferred || !text.PendsHeader(keyword))
        {
            return text.PositionOf(end);
        }

        pending.Start(text.PositionOf(end), text.PositionOf(keyword + EndStreamKeyword.Length));
        return pending.Decide(text, endsRange, out header);
    }
}
