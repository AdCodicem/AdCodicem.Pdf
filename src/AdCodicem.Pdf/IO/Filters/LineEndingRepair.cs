using System.IO.Compression;

namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// Looks for the one end-of-line edit that makes a zlib stream's checksum agree with its data again, after a tool that
/// converts line endings changed a CR, LF or CR LF inside it (#142).
/// </summary>
/// <remarks>
/// <para>
/// Such a tool changes the bytes of compressed streams as it does those of text. The data then often decodes to its end
/// to something close to what was compressed, and its checksum disagrees. Undoing the change at the right byte makes it
/// agree: the checksum, not a guess, says which edit is right. Each candidate — every <see cref="LineEndingEdit"/> each
/// line feed or carriage return of the data allows, in the order of the data — is decoded as zlib, whose inflater checks
/// the checksum, and the first that decodes to its end with a checksum that agrees is the repair. A wrong edit that
/// shifts the bytes after it soon turns the data corrupt, and costs what decodes before; one that replaces a byte costs a
/// whole decoding. One edit only: a stream that needs two is left as it is.
/// </para>
/// <para>
/// The search is bounded by <see cref="SearchFactor"/> times what decoding the damaged data once costs: bytes handed to
/// the inflater and bytes it decodes, each candidate charged <see cref="CandidateCost"/> more. That bound is no guard
/// (ADR 34): only data whose checksum disagrees is searched, and no valid file holds any, so no valid file reaches it.
/// </para>
/// </remarks>
internal static class LineEndingRepair
{
    /// <summary>
    /// How many times the cost of decoding the damaged data once the search may spend: it keeps the search linear in the
    /// data, as reading damaged Flate data again is (<see cref="FlateFilter"/>), and searches whole a stream of a few
    /// kilobytes, which holds a few dozen candidates. Only data whose checksum disagrees reaches it, which no valid
    /// file holds: an internal constant, not a guard (ADR 34).
    /// </summary>
    /// <remarks>
    /// The search itself is quadratic in its candidates — each decodes the data again from its start, since the framework's
    /// inflater keeps no state a candidate could resume from —, so that no fixed factor reaches every edit of a long
    /// stream: one 8,854 bytes into a 16,979-byte stream of the committed corpus needs 116. It is left as decoded rather than
    /// the factor raised, which every checksum that disagrees and that no edit repairs would pay in full (#800).
    /// </remarks>
    internal const int SearchFactor = 64;

    /// <summary>
    /// What a candidate costs beyond the bytes it hands over and decodes, weighed as so many bytes: an inflater set up for
    /// each, and the exception it throws when the candidate faults, some 2 KB allocated and about as long as inflating
    /// a few kilobytes, as measured. A search of candidates that each fault at once stays bounded by their number too: a
    /// sixty-fourth of what the damaged data and its decoding weigh.
    /// </summary>
    internal const int CandidateCost = 4096;

    /// <summary>The length of a zlib header without a preset dictionary, which no edit is made in.</summary>
    private const int ZlibHeaderLength = 2;

    /// <summary>
    /// Looks for the end-of-line edit that makes zlib data <paramref name="data"/>, whose checksum disagrees with what it
    /// decodes to, decode to its end with a checksum that agrees.
    /// </summary>
    /// <param name="data">The zlib data, its header included.</param>
    /// <param name="searchEnd">Where the candidates end: past the checksum, as far as is known; at most the data's end.</param>
    /// <param name="budget">The most the search may spend, in bytes handed over and decoded.</param>
    /// <param name="maxLength">The most the data may decode to.</param>
    /// <param name="buffer">A buffer to decode into, whose contents are discarded.</param>
    /// <param name="index">Where in <paramref name="data"/> the byte the edit is made at lies; -1 when none was found.</param>
    /// <param name="edit">The edit found, or <see cref="LineEndingEdit.None"/>.</param>
    /// <param name="count">What counts the work of the search, or null.</param>
    /// <returns>Whether an edit was found within the budget.</returns>
    public static bool TryFind(
        ReadOnlyMemory<byte> data, int searchEnd, long budget, int maxLength, byte[] buffer, out int index, out LineEndingEdit edit,
        PdfLimitGuard.DecodingCount? count = null)
    {
        var end = Math.Min(searchEnd, data.Length);
        long spent = 0;
        Span<LineEndingEdit> edits = stackalloc LineEndingEdit[2];

        for (var i = ZlibHeaderLength; i < end; i++)
        {
            var candidates = Candidates(data.Span, i, edits);

            for (var k = 0; k < candidates; k++)
            {
                switch (Try(data, i, edits[k], budget, maxLength, buffer, ref spent, count))
                {
                    case Outcome.Verified:
                        index = i;
                        edit = edits[k];
                        return true;

                    case Outcome.Exhausted:
                        index = -1;
                        edit = LineEndingEdit.None;
                        return false;
                }
            }
        }

        index = -1;
        edit = LineEndingEdit.None;
        return false;
    }

    /// <summary>Writes the edits the byte at <paramref name="i"/> allows into <paramref name="edits"/>, and gives their number.</summary>
    private static int Candidates(ReadOnlySpan<byte> data, int i, Span<LineEndingEdit> edits)
    {
        switch (data[i])
        {
            case (byte)'\n':
                edits[0] = LineEndingEdit.CarriageReturnInserted;
                edits[1] = LineEndingEdit.LineFeedReplaced;
                return 2;

            case (byte)'\r' when i + 1 < data.Length && data[i + 1] == (byte)'\n':
                edits[0] = LineEndingEdit.CarriageReturnDropped;
                edits[1] = LineEndingEdit.LineFeedInserted;
                return 2;

            case (byte)'\r':
                edits[0] = LineEndingEdit.LineFeedInserted;
                return 1;

            default:
                return 0;
        }
    }

    /// <summary>
    /// Decodes <paramref name="data"/> with <paramref name="edit"/> made at <paramref name="index"/> as zlib, keeping nothing
    /// of what it decodes to, and says whether its checksum agrees, adding what it cost to <paramref name="spent"/>.
    /// </summary>
    private static Outcome Try(
        ReadOnlyMemory<byte> data, int index, LineEndingEdit edit, long budget, int maxLength, byte[] buffer, ref long spent, PdfLimitGuard.DecodingCount? count)
    {
        using var input = new EditedFlateInput(data, index, edit);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true);
        long decoded = 0;
        spent += CandidateCost;

        try
        {
            int read;

            while ((read = zlib.Read(buffer, 0, buffer.Length)) > 0)
            {
                decoded += read;

                // Data that decodes past the bound cannot be checked, and is no repair.
                if (decoded > maxLength)
                {
                    spent += input.BytesRead + decoded;
                    return spent > budget ? Outcome.Exhausted : Outcome.Disagrees;
                }

                if (spent + input.BytesRead + decoded > budget)
                {
                    return Outcome.Exhausted;
                }
            }
        }
        catch (Exception exception) when (FlateFilter.IsInflaterFault(exception))
        {
            // A checksum that still disagrees, or data the edit turned corrupt.
            spent += input.BytesRead + decoded;
            return spent > budget ? Outcome.Exhausted : Outcome.Disagrees;
        }
        finally
        {
            count?.AddInflated(input.BytesRead, decoded);
        }

        spent += input.BytesRead + decoded;

        // Data that ran out lacks the checksum it would be checked against.
        return input.ReadPastEnd ? (spent > budget ? Outcome.Exhausted : Outcome.Disagrees) : Outcome.Verified;
    }

    /// <summary>What decoding one candidate said.</summary>
    private enum Outcome
    {
        /// <summary>Its checksum agrees with what it decoded to.</summary>
        Verified,

        /// <summary>It did not decode to an end its checksum agrees with.</summary>
        Disagrees,

        /// <summary>The search spent its budget.</summary>
        Exhausted,
    }
}
