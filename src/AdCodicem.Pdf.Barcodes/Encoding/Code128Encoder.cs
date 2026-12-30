using System.Text;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Encodes a text as the symbol characters of a Code 128, the fewest its three code sets allow (ISO/IEC 15417).</summary>
/// <remarks>
/// <para>
/// Set A has the controls, the digits and the capitals; B, all that prints; C, pairs of digits. From each place of the text, in each set, the
/// cost of the rest is worked out from the end backward: its symbol characters first, then how many of them change the set or
/// shift out of it for one character. The symbol is then read forward along the least cost.
/// </para>
/// <para>
/// Where several ways cost the same, a fixed order settles it: the symbol starts in C before B before A, and goes on in its set before it
/// shifts, shifts before it changes, and changes to C before B before A.
/// </para>
/// </remarks>
internal static class Code128Encoder
{
    private const int SetA = 0;
    private const int SetB = 1;
    private const int SetC = 2;
    private const int Sets = 3;

    private const byte Shift = 98;
    private const byte Function1 = 102;
    private const byte Stop = 106;

    /// <summary>FNC1 in the text encoded: the first character past ASCII, which no caller's text has.</summary>
    private const char Fnc1 = '\x80';

    /// <summary>What separates two elements in GS1 data, and is written as FNC1: a control, which no element holds.</summary>
    private const char GroupSeparator = '\x1D';

    /// <summary>What a symbol has beside its text: its start, its check and its stop characters.</summary>
    private const int Overhead = 3;

    /// <summary>The most characters a code can hold: pairs of digits, one symbol character each.</summary>
    private const int MaximumLength = 2 * (Code128.MaximumSymbolCharacters - Overhead);

    /// <summary>What a symbol character costs, against the 1 of a change: more than every change of the longest text.</summary>
    private const int Character = 1 << 12;

    /// <summary>The cost of what cannot be: above any other, and far enough from the largest integer for costs to be added to it.</summary>
    private const int Impossible = 1 << 28;

    /// <summary>
    /// The widths of the 107 symbol characters, by value: three bars and three spaces of 11 modules in all, but the stop character, which has a
    /// bar more, of 2 modules.
    /// </summary>
    private static ReadOnlySpan<byte> Widths =>
        "212222222122222221121223121322131222122213122312132212221213221312231212112232122132122231113222"u8 +
        "123122123221223211221132221231213212223112312131311222321122321221312212322112322211212123212321"u8 +
        "232121111323131123131321112313132113132311211313231113231311112133112331132131113123113321133121"u8 +
        "313121211331231131213113213311213131311123311321331121312113312311332111314111221411431111111224"u8 +
        "111422121124121421141122141221112214112412122114122411142112142211241211221114413111241112134111"u8 +
        "111242121142121241114212124112124211411212421112421211212141214121412121111143111341131141114113"u8 +
        "1143114111134113111131411141313111414111312114122112142112322331112"u8;

    /// <summary>Encodes a text.</summary>
    /// <exception cref="ArgumentException">The text is empty, too long, or holds a character outside ASCII.</exception>
    public static LinearPattern Encode(string text)
    {
        Check(text);
        return Symbol(text, nameof(text));
    }

    /// <summary>Encodes GS1 data: FNC1 first, which says that it is some, and in the place of each separator.</summary>
    /// <param name="text">The element string, a group separator (U+001D) after each element that needs one.</param>
    /// <exception cref="ArgumentException">The text is empty, too long, or holds a character outside ASCII.</exception>
    public static LinearPattern EncodeGs1(string text)
    {
        Check(text);
        return Symbol(Fnc1 + text.Replace(GroupSeparator, Fnc1), nameof(text));
    }

    /// <summary>Refuses a text no code holds, before any work.</summary>
    private static void Check(string text)
    {
        if (text.Length == 0)
        {
            throw new ArgumentException("A Code 128 needs a text, and none was given.", nameof(text));
        }

        if (text.Length > MaximumLength)
        {
            throw TooLong(FormattableString.Invariant($"{MaximumLength} characters, all digits,"), text.Length, nameof(text));
        }

        if (!Ascii.IsValid(text))
        {
            var place = text.AsSpan().IndexOfAnyExceptInRange('\0', '\x7F');
            throw new ArgumentException(
                FormattableString.Invariant($"A Code 128 holds ASCII alone, and the text has U+{(int)text[place]:X4} at {place}."), nameof(text));
        }

    }

    private static LinearPattern Symbol(ReadOnlySpan<char> text, string name)
    {
        // Sized by the text's length, which Check bounds.
        Span<int> costs = stackalloc int[(text.Length + 1) * Sets];
        Weigh(text, costs);

        var set = SetC;

        for (var candidate = SetB; candidate >= SetA; candidate--)
        {
            set = costs[candidate] < costs[set] ? candidate : set;
        }

        var count = (costs[set] / Character) + Overhead;

        if (count > Code128.MaximumSymbolCharacters)
        {
            throw TooLong(FormattableString.Invariant($"{Code128.MaximumSymbolCharacters} symbol characters, {Overhead} of them its own,"), count, name);
        }

        Span<byte> values = stackalloc byte[Code128.MaximumSymbolCharacters];
        Write(text, costs, set, values[..count]);
        return Pattern(values[..count]);
    }

    /// <summary>Works out what each place of the text costs to encode from, in each set, a change of set first included.</summary>
    private static void Weigh(ReadOnlySpan<char> text, Span<int> costs)
    {
        costs[^Sets..].Clear();
        Span<int> staying = stackalloc int[Sets];

        for (var place = text.Length - 1; place >= 0; place--)
        {
            for (var set = SetA; set <= SetC; set++)
            {
                staying[set] = Staying(text, costs, place, set);
            }

            for (var set = SetA; set <= SetC; set++)
            {
                var cost = staying[set];

                for (var other = SetA; other <= SetC; other++)
                {
                    cost = int.Min(cost, other == set ? cost : staying[other] + Character + 1);
                }

                costs[(place * Sets) + set] = cost;
            }
        }
    }

    /// <summary>Gives what the text costs from a place in a set, its next character encoded there or shifted.</summary>
    private static int Staying(ReadOnlySpan<char> text, ReadOnlySpan<int> costs, int place, int set)
    {
        if (text[place] == Fnc1)
        {
            return Character + costs[((place + 1) * Sets) + set];
        }

        if (set == SetC)
        {
            return IsPair(text, place) ? Character + costs[((place + 2) * Sets) + SetC] : Impossible;
        }

        var next = costs[((place + 1) * Sets) + set];
        return Holds(set, text[place]) ? Character + next : (2 * Character) + 1 + next;
    }

    /// <summary>Writes the values of the symbol along the least cost.</summary>
    private static void Write(ReadOnlySpan<char> text, ReadOnlySpan<int> costs, int set, Span<byte> values)
    {
        var check = Start(set);
        var written = 0;
        values[written++] = (byte)check;

        for (var place = 0; place < text.Length;)
        {
            // Going on in the set, shifted or not, comes before a change that costs the same.
            if (Staying(text, costs, place, set) != costs[(place * Sets) + set])
            {
                var from = set;
                set = SetC;

                while (set == from || Staying(text, costs, place, set) + Character + 1 != costs[(place * Sets) + from])
                {
                    set--;
                }

                Add(values, Change(set));
            }

            if (text[place] == Fnc1)
            {
                Add(values, Function1);
                place++;
                continue;
            }

            if (set == SetC)
            {
                Add(values, (byte)(((text[place] - '0') * 10) + text[place + 1] - '0'));
                place += 2;
                continue;
            }

            if (!Holds(set, text[place]))
            {
                Add(values, Shift);
            }

            Add(values, Value(text[place]));
            place++;
        }

        values[written++] = (byte)(check % 103);
        values[written] = Stop;

        void Add(Span<byte> room, byte value)
        {
            check += written * value;
            room[written++] = value;
        }
    }

    /// <summary>Gives the bars of the symbol characters.</summary>
    private static LinearPattern Pattern(ReadOnlySpan<byte> values)
    {
        var elements = new byte[(values.Length * 6) + 1];

        for (var index = 0; index < elements.Length; index++)
        {
            // The stop character is the last of the table, and of the symbol: its seventh width follows its six others in both.
            var character = int.Min(index / 6, values.Length - 1);
            elements[index] = (byte)(Widths[(values[character] * 6) + index - (character * 6)] - '0');
        }

        return new(elements);
    }

    private static bool Holds(int set, char character) => set == SetA ? character < 96 : character >= 32;

    private static bool IsPair(ReadOnlySpan<char> text, int place) =>
        place + 1 < text.Length && char.IsAsciiDigit(text[place]) && char.IsAsciiDigit(text[place + 1]);

    /// <summary>Gives a character's value, in the set that holds it: what both hold has the same in each.</summary>
    private static byte Value(char character) => (byte)(character < 32 ? character + 64 : character - 32);

    private static int Start(int set) => 103 + set;

    /// <summary>Gives the character that changes to a set, the same whatever the set it is in: 101 to A, 100 to B, 99 to C.</summary>
    private static byte Change(int set) => (byte)(101 - set);

    private static ArgumentException TooLong(string capacity, int length, string name) =>
        new(FormattableString.Invariant($"A Code 128 holds {capacity} at most, and the text takes {length}."), name);
}
