namespace AdCodicem.Pdf.Barcodes;

/// <summary>Cuts a content into the segments of a QR Code, numeric, alphanumeric and byte, that take the fewest bits (ISO/IEC 18004, 7.4).</summary>
/// <remarks>
/// <para>
/// A digit takes 4 bits, 3 and 3 in turn, an alphanumeric character 6 and 5, a byte 8: what a character costs depends on its mode and on its
/// place in the segment, six states in all. The cost of the rest is worked out from the end backward, for each state: its bits first, then how
/// many segments it has. The content is then read forward along the least cost.
/// </para>
/// <para>
/// Where several ways cost the same, a segment goes on rather than ends, and one starts in the numeric mode before the alphanumeric before the byte
/// mode, the order of the standard.
/// </para>
/// </remarks>
// Gs1Data joins here: FNC1 is a mode indicator before the first segment, and its separator is % in an alphanumeric segment, %% being a percent sign.
internal static class QrCodeSegments
{
    /// <summary>How many ranges of versions there are, 1 to 9, 10 to 26 and 27 to 40: the lengths of the segments take more bits in each.</summary>
    public const int Ranges = 3;

    private const int States = 6;
    private const int Modes = 3;
    private const int Numeric = 0;
    private const int Alphanumeric = 1;
    private const int Byte = 2;

    /// <summary>What a bit costs, against the 1 of a segment: more than the segments of the longest content, 7,089 characters.</summary>
    private const int Bit = 1 << 13;

    /// <summary>A cost above any other: that of 7,089 bytes, each in a segment, is under it.</summary>
    private const int Impossible = int.MaxValue;

    /// <summary>The bits of a segment's length, by range and mode (table 3), four for its mode added.</summary>
    private static ReadOnlySpan<byte> Headers => [14, 13, 12, 16, 15, 20, 18, 17, 20];

    /// <summary>What the next character costs in each state: after three digits or none, one, two; after two alphanumeric characters or none, one; after a byte.</summary>
    private static ReadOnlySpan<byte> Steps => [4, 3, 3, 6, 5, 8];

    private static ReadOnlySpan<byte> Next => [1, 2, 0, 4, 3, 5];

    private static ReadOnlySpan<byte> ModeOf => [Numeric, Numeric, Numeric, Alphanumeric, Alphanumeric, Byte];

    private static ReadOnlySpan<byte> FirstState => [0, 3, 5];

    /// <summary>Works out the segments.</summary>
    /// <param name="content">The content, in bytes, of which there is one at least and 7,089 at most.</param>
    /// <param name="range">The range of the version, from 0.</param>
    /// <param name="bytesAlone">Whether the content is one segment of bytes, whatever it is made of.</param>
    /// <param name="plan">
    /// Where they are written, a byte for each of the content: a bit for each state, set where another segment starts there; and in the highest
    /// two, the mode it would have.
    /// </param>
    /// <returns>How many bits the segments take, with their headers.</returns>
    public static int Plan(ReadOnlySpan<byte> content, int range, bool bytesAlone, Span<byte> plan)
    {
        Span<int> costs = stackalloc int[States];
        Span<int> after = stackalloc int[States];
        costs.Clear();
        var opening = 0;

        for (var place = content.Length - 1; place >= 0; place--)
        {
            costs.CopyTo(after);
            opening = Impossible;
            var mode = 0;

            for (var candidate = bytesAlone ? Byte : Numeric; candidate <= Byte; candidate++)
            {
                if (Holds(candidate, content[place]))
                {
                    var state = FirstState[candidate];
                    var cost = ((Headers[(range * Modes) + candidate] + Steps[state]) * Bit) + 1 + after[Next[state]];
                    (opening, mode) = cost < opening ? (cost, candidate) : (opening, mode);
                }
            }

            var starts = mode << States;

            for (var state = 0; state < States; state++)
            {
                var going = Holds(ModeOf[state], content[place]) ? (Steps[state] * Bit) + after[Next[state]] : Impossible;
                costs[state] = int.Min(going, opening);
                starts |= opening < going ? 1 << state : 0;
            }

            plan[place] = (byte)starts;
        }

        return opening / Bit;
    }

    /// <summary>Writes the segments.</summary>
    /// <param name="content">The content.</param>
    /// <param name="range">The range of the version.</param>
    /// <param name="plan">What <see cref="Plan"/> wrote.</param>
    /// <param name="writer">Where they go.</param>
    public static void Write(ReadOnlySpan<byte> content, int range, ReadOnlySpan<byte> plan, ref BitWriter writer)
    {
        for (var start = 0; start < content.Length;)
        {
            var mode = plan[start] >> States;
            var end = start + 1;

            for (var state = Next[FirstState[mode]]; end < content.Length && (plan[end] >> state & 1) == 0; state = Next[state])
            {
                end++;
            }

            // The indicators of the modes are 1, 2 and 4.
            writer.Write(1 << mode, 4);
            writer.Write(end - start, Headers[(range * Modes) + mode] - 4);
            Write(content[start..end], mode, ref writer);
            start = end;
        }
    }

    private static void Write(ReadOnlySpan<byte> segment, int mode, ref BitWriter writer)
    {
        // Digits go by three, alphanumeric characters by two, and what is left at the end in the bits of the first ones of a group.
        var (group, radix) = mode switch { Numeric => (3, 10), Alphanumeric => (2, 45), _ => (1, 256) };

        for (var place = 0; place < segment.Length; place += group)
        {
            var (value, bits, state) = (0, 0, FirstState[mode]);

            foreach (var character in segment[place..int.Min(place + group, segment.Length)])
            {
                value = (value * radix) + (mode == Byte ? character : Alphanumerics(character));
                bits += Steps[state];
                state = Next[state];
            }

            writer.Write(value, bits);
        }
    }

    private static bool Holds(int mode, byte character) =>
        mode == Byte || (mode == Numeric ? character is >= (byte)'0' and <= (byte)'9' : Alphanumerics(character) >= 0);

    /// <summary>Gives the value of an alphanumeric character (table 5), that of a digit being the digit's, or -1.</summary>
    private static int Alphanumerics(byte character) => character switch
    {
        >= (byte)'0' and <= (byte)'9' => character - '0',
        >= (byte)'A' and <= (byte)'Z' => character - 'A' + 10,
        _ => " $%*+-./:"u8.IndexOf(character) is >= 0 and var place ? place + 36 : -1,
    };
}
