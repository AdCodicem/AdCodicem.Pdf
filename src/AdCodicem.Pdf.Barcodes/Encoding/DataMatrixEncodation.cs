namespace AdCodicem.Pdf.Barcodes;

/// <summary>Writes a content in the codewords of a Data Matrix, in the encodations that make it shortest (ISO/IEC 16022, 5.2).</summary>
/// <remarks>
/// <para>
/// The choices are worked out from the last character to the first: what the rest takes is known, in each encodation and at each place in a group of its characters, before
/// what is in front of it. Where two choices take as many codewords, the first in the order of the standard is made: ASCII, C40, Text, X12, EDIFACT, Base 256.
/// A pair of digits is so taken before a digit alone, an encodation is left rather than going on, and a run of bytes that says its length comes before one that goes to the
/// end of the symbol.
/// </para>
/// <para>
/// The end of a symbol saves a codeword, which a content that ends before it does not have: a group left without going back to ASCII, or bytes whose number is left out.
/// The choices are so worked out for a symbol the content fills, or for one with room left.
/// </para>
/// <para>
/// In GS1 data, what separates two elements is written as FNC1, which GS1 prefers to the control character it stands for. It takes as many codewords, one in ASCII and two values
/// in C40 and Text, so that the choices are the same. Base 256 has no FNC1, and never holds GS1 data: what is all in ASCII is no longer in ASCII than in bytes.
/// </para>
/// </remarks>
internal static class DataMatrixEncodation
{
    /// <summary>FNC1, in ASCII.</summary>
    public const byte Function1 = 232;

    /// <summary>FNC1 in C40 and Text: the character 27 of the second set, after what shifts to it.</summary>
    private const int ShiftedFunction1 = 40 + 27;

    private const int C40 = 0;
    private const int Text = 1;
    private const int X12 = 2;

    /// <summary>The choices made in ASCII before a character, in the lowest three bits of the plan.</summary>
    private const int Single = 0;
    private const int Pair = 1;
    private const int LatchTriplets = 2;
    private const int LatchEdifact = 5;
    private const int LatchBytes = 6;
    private const int BytesToEnd = 7;

    /// <summary>The bits of the plan set where an encodation is left before a character: one for C40, Text, X12, four for the places of EDIFACT, one for Base 256.</summary>
    private const int LeaveTriplets = 1 << 3;
    private const int LeaveEdifact = 1 << 6;
    private const int LeaveBytes = 1 << 10;

    private const int Unlatch = 254;
    private const int EdifactUnlatch = 31;
    private const int UpperShift = 235;

    /// <summary>The longest run of bytes whose number takes one codeword.</summary>
    private const int ShortRun = 249;

    /// <summary>A cost above any other, to which those of a content can be added.</summary>
    private const int Impossible = 1 << 28;

    /// <summary>The codewords that go from ASCII to C40, Text, X12, EDIFACT and Base 256.</summary>
    private static ReadOnlySpan<byte> Latches => [230, 239, 238, 240, 231];

    /// <summary>Works out the encodations.</summary>
    /// <param name="content">The content, in bytes, of which there is one at least.</param>
    /// <param name="full">Whether it fills the symbol, to its last codeword; there is one left at least otherwise.</param>
    /// <param name="plan">Where the choices are written, one for each byte.</param>
    /// <returns>How many codewords it takes.</returns>
    public static int Plan(ReadOnlySpan<byte> content, bool full, Span<ushort> plan)
    {
        var end = content.Length;

        // After the last character: a group of three is whole, and one of four needs what ends it. The standard lets a shift complete a group at the end of a full symbol, which
        // saves nothing: the shortest start of the run that leaves whole groups after it takes no more codewords in ASCII than in groups.
        var stop = full ? 0 : 1;
        Span<int> triplets = [stop, Impossible, Impossible, stop, Impossible, Impossible, stop, Impossible, Impossible];
        Span<int> edifact = [stop, 1, 1, 0];
        Span<int> going = stackalloc int[4];
        var (ascii, asciiAfter) = (0, Impossible);
        var (bytes, bytesEnd) = (0, end);

        for (var place = end - 1; place >= 0; place--)
        {
            var character = content[place];
            var choice = Single;
            var cost = (character < 128 ? 1 : 2) + ascii;
            var leaves = 0;

            if (place + 1 < end && char.IsAsciiDigit((char)character) && char.IsAsciiDigit((char)content[place + 1]) && 1 + asciiAfter <= cost)
            {
                (cost, choice) = (1 + asciiAfter, Pair);
            }

            asciiAfter = ascii;

            for (var set = C40; set <= X12; set++)
            {
                var costs = triplets.Slice(3 * set, 3);
                var count = Values(set, character).Count;

                for (var phase = 0; phase < 3; phase++)
                {
                    // Two codewords for each group begun.
                    going[phase] = count == 0 ? Impossible : (2 * (((phase + count + 2) / 3) - ((phase + 2) / 3))) + costs[(phase + count) % 3];
                }

                going[..3].CopyTo(costs);
                (cost, choice) = 1 + costs[0] < cost ? (1 + costs[0], LatchTriplets + set) : (cost, choice);
            }

            for (var phase = 0; phase < 4; phase++)
            {
                // Four characters of six bits, in three codewords.
                going[phase] = character is >= 32 and <= 94 ? (phase < 3 ? 1 : 0) + edifact[(phase + 1) % 4] : Impossible;
            }

            going.CopyTo(edifact);
            (cost, choice) = 1 + edifact[0] < cost ? (1 + edifact[0], LatchEdifact) : (cost, choice);

            // Of the runs that take as few, the shortest is kept: where it is a long one, no short run is better by more than the codeword it saves.
            bytes++;
            var run = 1 + (bytesEnd - place > ShortRun ? 2 : 1) + bytes;
            (cost, choice) = run < cost ? (run, LatchBytes) : (cost, choice);
            (cost, choice) = full && 2 + end - place < cost ? (2 + end - place, BytesToEnd) : (cost, choice);
            ascii = cost;

            for (var set = C40; set <= X12; set++)
            {
                // The last codeword of a symbol is in ASCII without a word.
                var leaving = full && cost == 1 ? cost : 1 + cost;
                leaves |= Leave(ref triplets[3 * set], leaving) ? LeaveTriplets << set : 0;
            }

            for (var phase = 0; phase < 4; phase++)
            {
                // So are the last two after EDIFACT; within a group, its fourth character ends it for nothing.
                var leaving = phase == 3 || (phase == 0 && full && cost <= 2) ? cost : 1 + cost;
                leaves |= Leave(ref edifact[phase], leaving) ? LeaveEdifact << phase : 0;
            }

            if (Leave(ref bytes, cost))
            {
                leaves |= LeaveBytes;
                bytesEnd = place;
            }

            plan[place] = (ushort)(choice | leaves);
        }

        return ascii;
    }

    /// <summary>Writes the content.</summary>
    /// <param name="content">The content.</param>
    /// <param name="gs1">Whether it is GS1 data.</param>
    /// <param name="plan">What <see cref="Plan"/> wrote, for a symbol the content fills or not, as it does this one.</param>
    /// <param name="codewords">The data codewords of the symbol, all of them.</param>
    /// <param name="used">How many are written before the content.</param>
    /// <returns>How many are written, the content included.</returns>
    public static int Write(ReadOnlySpan<byte> content, bool gs1, ReadOnlySpan<ushort> plan, Span<byte> codewords, int used)
    {
        for (var place = 0; place < content.Length;)
        {
            var character = content[place];

            switch (plan[place] & 7)
            {
                case Single when character < 128:
                    codewords[used++] = IsSeparator(character, gs1) ? Function1 : (byte)(character + 1);
                    place++;
                    break;
                case Single:
                    codewords[used++] = UpperShift;
                    codewords[used++] = (byte)(character - 127);
                    place++;
                    break;
                case Pair:
                    codewords[used++] = (byte)(130 + ((character - '0') * 10) + content[place + 1] - '0');
                    place += 2;
                    break;
                case var latch:
                    codewords[used++] = Latches[int.Min(latch, LatchBytes) - LatchTriplets];
                    place = latch switch
                    {
                        < LatchEdifact => WriteTriplets(content, gs1, plan, latch - LatchTriplets, place, codewords, ref used),
                        LatchEdifact => WriteEdifact(content, plan, place, codewords, ref used),
                        _ => WriteBytes(content, plan, place, latch == BytesToEnd, codewords, ref used),
                    };
                    break;
            }
        }

        return used;
    }

    private static int WriteTriplets(ReadOnlySpan<byte> content, bool gs1, ReadOnlySpan<ushort> plan, int set, int place, Span<byte> codewords, ref int used)
    {
        var (group, phase) = (0, 0);

        while (phase != 0 || (place < content.Length && (plan[place] & (LeaveTriplets << set)) == 0))
        {
            var (count, values) = Values(set, content[place]);
            values = IsSeparator(content[place++], gs1) ? ShiftedFunction1 : values;

            for (var scale = count switch { 1 => 1, 2 => 40, 3 => 1600, _ => 64_000 }; scale > 0; scale /= 40)
            {
                group = (group * 40) + (values / scale % 40);

                if (++phase == 3)
                {
                    codewords[used++] = (byte)((group + 1) >> 8);
                    codewords[used++] = (byte)(group + 1);
                    (group, phase) = (0, 0);
                }
            }
        }

        // A reader is back in ASCII at the last codeword of a symbol, and has none to read past it.
        var room = codewords.Length - used;

        if (room > 1 || (room == 1 && place == content.Length))
        {
            codewords[used++] = Unlatch;
        }

        return place;
    }

    private static int WriteEdifact(ReadOnlySpan<byte> content, ReadOnlySpan<ushort> plan, int place, Span<byte> codewords, ref int used)
    {
        while (true)
        {
            var (group, phase) = (0, 0);
            var left = false;

            for (; phase < 4 && !left; phase++)
            {
                left = place == content.Length || (plan[place] & (LeaveEdifact << phase)) != 0;

                // A reader is back in ASCII at the last two codewords of a symbol, where no group is begun, and would take what ends the encodation for a character.
                if (left && codewords.Length - used <= 2)
                {
                    return place;
                }

                group |= (left ? EdifactUnlatch : content[place++] & 0x3F) << (18 - (6 * phase));
            }

            for (var (shift, bits) = (16, 6 * phase); bits > 0; shift -= 8, bits -= 8)
            {
                codewords[used++] = (byte)(group >> shift);
            }

            if (left)
            {
                return place;
            }
        }
    }

    private static int WriteBytes(ReadOnlySpan<byte> content, ReadOnlySpan<ushort> plan, int start, bool toEnd, Span<byte> codewords, ref int used)
    {
        var end = toEnd ? content.Length : start + 1;

        while (end < content.Length && (plan[end] & LeaveBytes) == 0)
        {
            end++;
        }

        var length = end - start;

        // A run to the end of the symbol says 0 for its length.
        if (!toEnd && length > ShortRun)
        {
            Randomized(ShortRun + (length / 250), codewords, ref used);
            length %= 250;
        }

        Randomized(toEnd ? 0 : length, codewords, ref used);

        foreach (var value in content[start..end])
        {
            Randomized(value, codewords, ref used);
        }

        return end;
    }

    /// <summary>Writes a codeword of Base 256, to which its place in the symbol, from 1, adds a number that looks random (annex B.2).</summary>
    private static void Randomized(int value, Span<byte> codewords, ref int used)
    {
        codewords[used] = (byte)(value + (149 * (used + 1) % 255) + 1);
        used++;
    }

    /// <summary>Gives the values a character takes in C40, Text or X12, none where the encodation has it not, as the digits of a number in base 40.</summary>
    private static (int Count, int Values) Values(int set, byte character)
    {
        // Past ASCII, a shift to the second set and an upper shift come before the character 128 below.
        if (character >= 128)
        {
            var (count, values) = set == X12 ? (0, 0) : Values(set, (byte)(character - 128));
            return count switch { 0 => (0, 0), 1 => (3, (((1 * 40) + 30) * 40) + values), _ => (4, (((1 * 40) + 30) * 1600) + values) };
        }

        return character switch
        {
            (byte)' ' => (1, 3),
            >= (byte)'0' and <= (byte)'9' => (1, character - '0' + 4),
            >= (byte)'A' and <= (byte)'Z' when set != Text => (1, character - 'A' + 14),
            >= (byte)'a' and <= (byte)'z' when set == Text => (1, character - 'a' + 14),
            _ when set == X12 => character switch { (byte)'\r' => (1, 0), (byte)'*' => (1, 1), (byte)'>' => (1, 2), _ => (0, 0) },
            < 32 => (2, character),
            <= (byte)'/' => (2, 40 + character - '!'),
            <= (byte)'@' => (2, 40 + character - ':' + 15),
            >= (byte)'[' and <= (byte)'_' => (2, 40 + character - '[' + 22),

            // The letters of the other case, and what is around them.
            <= (byte)'Z' => (2, 80 + character - 'A' + 1),
            _ => (2, 80 + character - '`'),
        };
    }

    private static bool IsSeparator(byte character, bool gs1) => gs1 && character == Gs1Data.Separator;

    /// <summary>Leaves an encodation where that costs no more than going on.</summary>
    private static bool Leave(ref int cost, int leaving)
    {
        if (leaving > cost)
        {
            return false;
        }

        cost = leaving;
        return true;
    }
}
