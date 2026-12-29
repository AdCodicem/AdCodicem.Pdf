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
/// agree: the checksum, not a guess, says which edit is right, but for a chance <c>docs/threat-model.md</c> gives, higher in stored data. Every <see cref="LineEndingEdit"/> each line feed or carriage
/// return of the data allows is tried, and the first whose checksum agrees is the repair. One edit only: a stream that needs two is
/// left as it is.
/// </para>
/// <para>
/// <see cref="LineEndingSearch"/> tells which edits agree at a cost linear in the data and in the edits (#810), and the
/// framework's inflater, which decodes every other stream, decodes the data with the edit found and checks the checksum
/// itself: no repair rests on the search alone. The few edits the search leaves unsettled, and those its budget did not
/// reach, are decoded by that inflater one after another, from the start of the data, within a budget of their own.
/// </para>
/// </remarks>
internal static class LineEndingRepair
{
    /// <summary>
    /// What the edits may cost for each byte of the data, in the unit of <see cref="LineEndingSearch.EditCost"/>: compressed
    /// bytes hold a line feed or a carriage return in 128, each allowing an edit or two, and an edit that falls back in
    /// step costs some 9,000 at most, the whole window multiplied. The most a repair of the committed corpus takes is
    /// some fifty. Only data whose checksum disagrees is searched, which no valid file holds: this and
    /// <see cref="CostPerDecodedByte"/> are internal constants, not guards (ADR 34).
    /// </summary>
    private const int CostPerByte = 128;

    /// <summary>
    /// What the edits may cost beside for each byte the data decodes to, which an edit that takes long to fall back in step may
    /// pass over.
    /// </summary>
    private const int CostPerDecodedByte = 8;

    /// <summary>
    /// How many times the cost of decoding the data once the edits the search left may cost, each decoding it from its start:
    /// bytes handed to the inflater and bytes it decodes. An internal constant, as the others are.
    /// </summary>
    internal const int WholeDecodings = 64;

    /// <summary>
    /// What an edit decoded whole costs beyond the bytes it hands over and decodes, weighed as so many bytes: an inflater set
    /// up for each, and the exception it throws when the edited data faults, about as long as inflating a few kilobytes, as measured.
    /// </summary>
    private const int WholeDecodingCost = 4096;

    /// <summary>Gives the most the edits of <paramref name="length"/> bytes that decode to <paramref name="decoded"/> may cost: linear in both.</summary>
    internal static long BudgetFor(long length, long decoded) => (CostPerByte * length) + (CostPerDecodedByte * decoded);

    /// <summary>
    /// Looks for the end-of-line edit that makes zlib data <paramref name="data"/>, whose checksum disagrees with what it
    /// decodes to, decode to its end with a checksum that agrees.
    /// </summary>
    /// <param name="data">The zlib data, its header included, whose deflate data the framework's inflater read to its end.</param>
    /// <param name="decoded">How many bytes it decodes to as it is.</param>
    /// <param name="budget">The most the edits may cost (<see cref="BudgetFor"/>).</param>
    /// <param name="maxLength">The most the data may decode to.</param>
    /// <param name="buffer">A buffer to decode into, whose contents are discarded.</param>
    /// <param name="index">Where in <paramref name="data"/> the byte the edit is made at lies; -1 when none was found.</param>
    /// <param name="edit">The edit found, or <see cref="LineEndingEdit.None"/>.</param>
    /// <param name="count">What counts the work of the search, or null.</param>
    /// <returns>Whether an edit was found within the budget.</returns>
    public static bool TryFind(
        ReadOnlyMemory<byte> data, long decoded, long budget, int maxLength, byte[] buffer, out int index, out LineEndingEdit edit,
        PdfLimitGuard.DecodingCount? count = null)
    {
        long confirming = 0;
        using var search = new LineEndingSearch(data, decoded, budget);
        var found = search.TryFind(
            (int at, LineEndingEdit tried, long left, out long cost) =>
            {
                var agrees = Decodes(data, at, tried, left, maxLength, buffer, out cost, count);
                confirming += cost;
                return agrees;
            },
            out index,
            out edit);

        // Data without a line ending was not read.
        if (search.BytesRead > 0)
        {
            count?.AddInflated(search.BytesRead, search.BytesDecoded + search.Spent - confirming);
        }

        return found || TryFindLeft(search, data, WholeDecodings * (data.Length + decoded), maxLength, buffer, out index, out edit, count);
    }

    /// <summary>Decodes the data with each edit <paramref name="search"/> left, from the first to the last, until one agrees or the budget is spent.</summary>
    private static bool TryFindLeft(
        LineEndingSearch search, ReadOnlyMemory<byte> data, long budget, int maxLength, byte[] buffer, out int index, out LineEndingEdit edit,
        PdfLimitGuard.DecodingCount? count)
    {
        Span<LineEndingEdit> edits = stackalloc LineEndingEdit[2];
        var bytes = data.Span[..Math.Min(search.StoppedAt, data.Length)];

        for (var at = NextLineEnding(bytes, LineEndingSearch.ZlibHeaderLength); at < bytes.Length; at = NextLineEnding(bytes, at + 1))
        {
            foreach (var tried in edits[..EditsAt(data.Span, at, edits)])
            {
                if (Agrees(at, tried) is { } agrees)
                {
                    index = agrees ? at : -1;
                    edit = agrees ? tried : LineEndingEdit.None;
                    return agrees;
                }
            }
        }

        // Those past where the search stopped, which it went over from the last to the first.
        for (var i = search.Unsettled.Count - 1; i >= 0; i--)
        {
            var (at, tried) = search.Unsettled[i];

            if (Agrees(at, tried) is { } agrees)
            {
                index = agrees ? at : -1;
                edit = agrees ? tried : LineEndingEdit.None;
                return agrees;
            }
        }

        index = -1;
        edit = LineEndingEdit.None;
        return false;

        // Whether the search ends with the edit, and how; null when it goes on.
        bool? Agrees(int at, LineEndingEdit tried)
        {
            budget -= WholeDecodingCost;

            if (Decodes(data, at, tried, budget, maxLength, buffer, out var cost, count))
            {
                return true;
            }

            budget -= cost;
            return budget < 0 ? false : null;
        }
    }

    private static int NextLineEnding(ReadOnlySpan<byte> data, int from)
    {
        var next = from < data.Length ? data[from..].IndexOfAny((byte)'\n', (byte)'\r') : -1;
        return next < 0 ? data.Length : from + next;
    }

    /// <summary>Writes the edits the line ending at <paramref name="at"/> allows into <paramref name="edits"/>, and gives their number.</summary>
    private static int EditsAt(ReadOnlySpan<byte> data, int at, Span<LineEndingEdit> edits)
    {
        if (data[at] == (byte)'\n')
        {
            edits[0] = LineEndingEdit.CarriageReturnInserted;
            edits[1] = LineEndingEdit.LineFeedReplaced;
            return 2;
        }

        if (at + 1 < data.Length && data[at + 1] == (byte)'\n')
        {
            edits[0] = LineEndingEdit.CarriageReturnDropped;
            edits[1] = LineEndingEdit.LineFeedInserted;
            return 2;
        }

        edits[0] = LineEndingEdit.LineFeedInserted;
        return 1;
    }

    /// <summary>
    /// Decodes <paramref name="data"/> with <paramref name="edit"/> made at <paramref name="index"/> as zlib, keeping nothing
    /// of what it decodes to, and determines whether it ends within its bounds with a checksum that agrees.
    /// </summary>
    private static bool Decodes(
        ReadOnlyMemory<byte> data, int index, LineEndingEdit edit, long budget, int maxLength, byte[] buffer, out long cost, PdfLimitGuard.DecodingCount? count)
    {
        using var input = new EditedFlateInput(data, index, edit);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true);
        long decoded = 0;

        try
        {
            int read;

            while ((read = zlib.Read(buffer, 0, buffer.Length)) > 0)
            {
                decoded += read;

                // Data that decodes past the bound cannot be checked, and is no repair.
                if (decoded > maxLength || input.BytesRead + decoded > budget)
                {
                    return false;
                }
            }

            // Data that ran out lacks the checksum it would be checked against.
            return !input.ReadPastEnd;
        }
        catch (Exception exception) when (FlateFilter.IsInflaterFault(exception))
        {
            return false;
        }
        finally
        {
            cost = input.BytesRead + decoded;
            count?.AddInflated(input.BytesRead, decoded);
        }
    }
}
