using System.Buffers;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Encodes bytes as the data codewords of a PDF417, the fewest its three compactions allow (ISO/IEC 15438, 5.4).</summary>
/// <remarks>
/// <para>
/// Text compaction packs two characters in a codeword, in four sub-modes; byte compaction, six bytes in five; numeric compaction, 44 digits in
/// fifteen. From each place of the content, in each state a decoder may be in, the cost of the rest is worked out from the end backward: its
/// codewords first, then how many times it shifts or changes. The codewords are then written forward along the least cost.
/// </para>
/// <para>
/// Where several ways cost the same, a fixed order settles it: going on as before comes before a shift for one character, that before a change of
/// sub-mode, and that before a change to text, bytes and digits, in this order. A run of digits takes the most it can.
/// </para>
/// </remarks>
internal static class Pdf417Compaction
{
    /// <summary>The most bytes a code can hold: digits, at the lowest level of correction (ISO/IEC 15438, 5.1.1).</summary>
    public const int MaximumLength = 2710;

    private const int Alpha = 0;
    private const int Lower = 1;
    private const int Mixed = 2;
    private const int Punctuation = 3;

    /// <summary>The states of text compaction: two for each sub-mode, the next value starting a codeword or ending one.</summary>
    private const int TextStates = 8;

    /// <summary>The first of the six states of byte compaction, by how many bytes the group in hand has.</summary>
    private const int Bytes = TextStates;

    private const int Group = 6;

    /// <summary>The state of numeric compaction, between two groups.</summary>
    private const int Digits = Bytes + Group;

    private const int States = Digits + 1;

    private const int MostDigits = 44;

    private const ushort LatchText = 900;
    private const ushort LatchBytes = 901;
    private const ushort LatchDigits = 902;
    private const ushort ShiftByte = 913;
    private const ushort LatchSixes = 924;

    /// <summary>The value that shifts from lower case to a capital for one character.</summary>
    private const int ShiftAlpha = 27;

    /// <summary>The value that shifts to punctuation for one character, and what fills the half of a codeword left.</summary>
    private const int ShiftPunctuation = 29;

    /// <summary>What a codeword costs, against the 1 of a shift or a change: more than all of those of the longest content.</summary>
    private const int Codeword = 1 << 13;

    /// <summary>The cost of what cannot be: above any other, and far enough from the largest integer for costs to be added to it.</summary>
    private const int Impossible = 1 << 28;

    /// <summary>The changes of sub-mode: from, to, and the value that says so.</summary>
    private static ReadOnlySpan<byte> SubModeLatches =>
    [
        Alpha, Lower, 27,
        Alpha, Mixed, 28,
        Lower, Mixed, 28,
        Mixed, Alpha, 28,
        Mixed, Lower, 27,
        Mixed, Punctuation, 25,
        Punctuation, Alpha, 29,
    ];

    /// <summary>The characters of the mixed sub-mode, by value from 0.</summary>
    private static ReadOnlySpan<byte> MixedCharacters => "0123456789&\r\t,:#-.$/+%*=^"u8;

    /// <summary>The characters of the punctuation sub-mode, by value from 0.</summary>
    private static ReadOnlySpan<byte> PunctuationCharacters => ";<>@[\\]_`~!\r\t,:\n-.$/\"|*()?{}'"u8;

    /// <summary>Encodes a content of <see cref="MaximumLength"/> bytes at most.</summary>
    /// <param name="content">The content, not empty.</param>
    /// <param name="codewords">Where the codewords are written, unless they are more than it holds.</param>
    /// <returns>How many codewords the content takes.</returns>
    public static int Encode(ReadOnlySpan<byte> content, Span<ushort> codewords)
    {
        var rented = ArrayPool<int>.Shared.Rent((content.Length + 1) * States);

        try
        {
            var costs = rented.AsSpan(0, (content.Length + 1) * States);
            Weigh(content, costs);
            var count = costs[Alpha] / Codeword;

            if (count <= codewords.Length)
            {
                Write(content, costs, codewords);
            }

            return count;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    /// <summary>Works out what each place of the content costs to encode from, in each state.</summary>
    private static void Weigh(ReadOnlySpan<byte> content, Span<int> costs)
    {
        costs[^States..].Clear();

        for (var place = content.Length - 1; place >= 0; place--)
        {
            var here = costs.Slice(place * States, States);

            for (var state = 0; state < States; state++)
            {
                here[state] = Staying(content, costs, place, state);
            }

            // A change costs more than nothing, so that the costs settle: a way through every state is the longest there is.
            for (var settled = false; !settled;)
            {
                settled = true;

                for (var state = 0; state < States; state++)
                {
                    var cost = Changing(here, state, out _, out _);

                    if (cost < here[state])
                    {
                        here[state] = cost;
                        settled = false;
                    }
                }
            }
        }
    }

    /// <summary>Gives what the content costs from a place in a state, what comes next encoded there or shifted.</summary>
    private static int Staying(ReadOnlySpan<byte> content, ReadOnlySpan<int> costs, int place, int state) => state switch
    {
        < TextStates => int.Min(Going(content, costs, place, state), int.Min(Shifting(content, costs, place, state, out _), ShiftingByte(costs, place, state))),
        < Digits => (state == Digits - 1 ? 0 : Codeword) + At(costs, place + 1, NextByte(state)),
        _ => Counting(content, costs, place, out _),
    };

    /// <summary>Gives what the content costs from a place with its next character in the sub-mode.</summary>
    private static int Going(ReadOnlySpan<byte> content, ReadOnlySpan<int> costs, int place, int state) =>
        Value(state / 2, content[place]) >= 0 ? Half(state) + At(costs, place + 1, state ^ 1) : Impossible;

    /// <summary>Gives what the content costs from a place with a shift to another sub-mode for one character, which fills a codeword with it.</summary>
    private static int Shifting(ReadOnlySpan<byte> content, ReadOnlySpan<int> costs, int place, int state, out (int Shift, int Value) values)
    {
        var subMode = state / 2;
        values = (ShiftPunctuation, subMode == Punctuation ? -1 : Value(Punctuation, content[place]));

        if (values.Value < 0 && subMode == Lower)
        {
            values = (ShiftAlpha, Value(Alpha, content[place]));
        }

        return values.Value >= 0 ? Codeword + 1 + At(costs, place + 1, state) : Impossible;
    }

    /// <summary>Gives what the content costs from a place with a shift to bytes for one, the only one of a text's a sub-mode outlives.</summary>
    private static int ShiftingByte(ReadOnlySpan<int> costs, int place, int state) => (2 * Codeword) + 1 + At(costs, place + 1, AfterByte(state));

    /// <summary>
    /// Gives the state after such a shift. A codeword half written is filled first: a decoder leaves out the shift that fills it, and takes the same value for a
    /// change to capitals in the punctuation sub-mode (5.4.2.4).
    /// </summary>
    private static int AfterByte(int state) => state == (2 * Punctuation) + 1 ? 2 * Alpha : state & ~1;

    /// <summary>Gives what the content costs from a place with a group of digits, and how many the group has.</summary>
    private static int Counting(ReadOnlySpan<byte> content, ReadOnlySpan<int> costs, int place, out int length)
    {
        var run = 0;
        var least = Impossible;
        length = 0;

        while (run < MostDigits && place + run < content.Length && char.IsAsciiDigit((char)content[place + run]))
        {
            run++;

            // A group that is not full is the last of its run: another would be taken for more of it.
            var rest = costs.Slice((place + run) * States, States);
            var after = run == MostDigits ? rest[Digits] : place + run == content.Length ? 0 : Changing(rest, Digits, out _, out _);
            var cost = ((run / 3) + 1) * Codeword + after;

            if (cost <= least)
            {
                (least, length) = (cost, run);
            }
        }

        return least;
    }

    /// <summary>Gives the least a state costs at a place when it changes there, and the change: the first of those that cost the same.</summary>
    /// <param name="costs">The costs at the place.</param>
    /// <param name="state">The state.</param>
    /// <param name="to">The state it changes to.</param>
    /// <param name="value">What says so: a value of text compaction, for another of its states, or a codeword.</param>
    private static int Changing(ReadOnlySpan<int> costs, int state, out int to, out int value)
    {
        (to, value) = (state, 0);
        var least = Impossible;

        if (state < TextStates)
        {
            for (var latch = 0; latch < SubModeLatches.Length; latch += 3)
            {
                var other = (SubModeLatches[latch + 1] * 2) + (~state & 1);

                if (SubModeLatches[latch] == state / 2 && Half(state) + 1 + costs[other] < least)
                {
                    (to, value) = (other, SubModeLatches[latch + 2]);
                    least = Half(state) + 1 + costs[other];
                }
            }
        }
        else if (Codeword + 1 + costs[Alpha] < least)
        {
            (to, value) = (Alpha, LatchText);
            least = Codeword + 1 + costs[Alpha];
        }

        if (state is < Bytes or Digits && Codeword + 1 + costs[Bytes] < least)
        {
            (to, value) = (Bytes, LatchBytes);
            least = Codeword + 1 + costs[Bytes];
        }

        if (state != Digits && Codeword + 1 + costs[Digits] < least)
        {
            (to, value) = (Digits, LatchDigits);
            least = Codeword + 1 + costs[Digits];
        }

        return least;
    }

    /// <summary>Writes the codewords along the least cost.</summary>
    private static void Write(ReadOnlySpan<byte> content, ReadOnlySpan<int> costs, Span<ushort> codewords)
    {
        var state = 2 * Alpha;
        var written = 0;

        // A group of digits that is not full is left, even for digits.
        var isLeaving = false;

        for (var place = 0; place < content.Length;)
        {
            var cost = At(costs, place, state);

            if (isLeaving || Staying(content, costs, place, state) != cost)
            {
                isLeaving = false;
                var from = state;
                Changing(costs.Slice(place * States, States), from, out state, out var value);

                if (state < TextStates && from < TextStates)
                {
                    Pack(codewords, ref written, from, value);
                }
                else if (state != Bytes)
                {
                    codewords[written++] = (ushort)value;
                }
                else
                {
                    // How many bytes follow says which of its two latches it is.
                    var start = place;

                    do
                    {
                        place++;
                        state = NextByte(state);
                    }
                    while (place < content.Length && Staying(content, costs, place, state) == At(costs, place, state));

                    WriteBytes(content[start..place], codewords, ref written);
                }
            }
            else if (state == Digits)
            {
                Counting(content, costs, place, out var length);
                WriteDigits(content.Slice(place, length), codewords, ref written);
                place += length;
                isLeaving = length < MostDigits;
            }
            else
            {
                if (Going(content, costs, place, state) == cost)
                {
                    Pack(codewords, ref written, state, Value(state / 2, content[place]));
                    state ^= 1;
                }
                else if (Shifting(content, costs, place, state, out var values) == cost)
                {
                    Pack(codewords, ref written, state, values.Shift);
                    Pack(codewords, ref written, state ^ 1, values.Value);
                }
                else
                {
                    codewords[written++] = ShiftByte;
                    codewords[written++] = content[place];
                    state = AfterByte(state);
                }

                place++;
            }
        }
    }

    /// <summary>Writes a value of text compaction: in a codeword filled for now, or in the half of the last one.</summary>
    private static void Pack(Span<ushort> codewords, ref int written, int state, int value)
    {
        if ((state & 1) == 0)
        {
            codewords[written++] = (ushort)((value * 30) + ShiftPunctuation);
        }
        else
        {
            codewords[written - 1] = (ushort)(codewords[written - 1] - ShiftPunctuation + value);
        }
    }

    private static void WriteBytes(ReadOnlySpan<byte> bytes, Span<ushort> codewords, ref int written)
    {
        codewords[written++] = bytes.Length % Group == 0 ? LatchSixes : LatchBytes;

        for (; bytes.Length >= Group; bytes = bytes[Group..])
        {
            var group = 0UL;

            foreach (var value in bytes[..Group])
            {
                group = (group << 8) | value;
            }

            for (var digit = Group - 2; digit >= 0; digit--)
            {
                codewords[written + digit] = (ushort)(group % 900);
                group /= 900;
            }

            written += Group - 1;
        }

        foreach (var value in bytes)
        {
            codewords[written++] = value;
        }
    }

    /// <summary>Writes a group of digits: the number they make after a 1, in base 900.</summary>
    private static void WriteDigits(ReadOnlySpan<byte> digits, Span<ushort> codewords, ref int written)
    {
        var number = codewords.Slice(written, (digits.Length / 3) + 1);
        number.Clear();
        number[^1] = 1;

        foreach (var digit in digits)
        {
            var carry = digit - '0';

            for (var index = number.Length - 1; index >= 0; index--)
            {
                carry += number[index] * 10;
                number[index] = (ushort)(carry % 900);
                carry /= 900;
            }
        }

        written += number.Length;
    }

    private static int At(ReadOnlySpan<int> costs, int place, int state) => costs[(place * States) + state];

    /// <summary>Gives what a value costs in a state of text compaction: a codeword where it starts one.</summary>
    private static int Half(int state) => (state & 1) == 0 ? Codeword : 0;

    private static int NextByte(int state) => state == Digits - 1 ? Bytes : state + 1;

    /// <summary>Gives a character's value in a sub-mode, or a negative number where it has none (ISO/IEC 15438, Table 5).</summary>
    private static int Value(int subMode, byte character) => (subMode, character) switch
    {
        (not Punctuation, (byte)' ') => 26,
        (Alpha, >= (byte)'A' and <= (byte)'Z') => character - 'A',
        (Lower, >= (byte)'a' and <= (byte)'z') => character - 'a',
        (Mixed, _) => MixedCharacters.IndexOf(character),
        (Punctuation, _) => PunctuationCharacters.IndexOf(character),
        (_, _) => -1,
    };
}
