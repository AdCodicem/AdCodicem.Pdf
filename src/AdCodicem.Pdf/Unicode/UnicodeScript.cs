namespace AdCodicem.Pdf.Unicode;

/// <summary>The script of each character (UAX #24), by the number <see cref="UnicodeScriptData.Codes"/> gives it.</summary>
internal static class UnicodeScript
{
    /// <summary>What a code point that is no character is of: Unicode's Unknown.</summary>
    public const int Unknown = 0;

    /// <summary>What a character several scripts share is of, such as a digit or a comma: Unicode's Common.</summary>
    public static int Common { get; } = NumberOf("Zyyy");

    /// <summary>What a mark that takes the script of what it is on is of: Unicode's Inherited.</summary>
    public static int Inherited { get; } = NumberOf("Zinh");

    /// <summary>
    /// The scripts whose letters join, change with their neighbors, are not in the order they are read in, or go from right to left:
    /// a glyph a character, in the order of the text, does not write them.
    /// </summary>
    private const string ShapedCodes =
        "Adlm Arab Armi Avst Chrs Cprt Elym Gara Hatr Hebr Hung Khar Lydi Mand Mani Mend Merc Mero Narb Nbat Nkoo Orkh Ougr Palm Phli Phlp Phnx Prti Rohg Samr Sarb Sogd Sogo Syrc Thaa Yezi "
        + "Ahom Bali Batk Beng Bhks Brah Bugi Buhd Cakm Cham Deva Diak Dogr Gong Gonm Gran Gujr Gukh Guru Hano Java Kali Kawi Khmr Khoj Knda Kthi Lana Laoo Lepc Limb Mahj Maka Marc Mlym Modi Mtei Mymr Nagm Nand Newa Orya Rjng Saur Shrd Sidd Sind Sinh Soyo Sund Sylo Tagb Takr Taml Tavt Telu Tglg Thai Tibt Tirh Tutg Zanb "
        + "Dupl Egyp Kits Mong Phag Plrd";

    private static readonly bool[] Shaped = NumbersOf(ShapedCodes);

    /// <summary>Korean's, whose letters make syllables: a font has these whole, or its letters are written apart.</summary>
    public static int Hangul { get; } = NumberOf("Hang");

    /// <summary>Thai's.</summary>
    public static int Thai { get; } = NumberOf("Thai");

    /// <summary>Lao's.</summary>
    public static int Lao { get; } = NumberOf("Laoo");

    /// <summary>Gets how many scripts have a number.</summary>
    public static int Count => UnicodeScriptData.Codes.Length / 4;

    /// <summary>Gives the ISO 15924 code of a script.</summary>
    public static string CodeOf(int script) => UnicodeScriptData.Codes.Substring(4 * script, 4);

    /// <summary>Gives the number of the script of an ISO 15924 code; -1 for one that no character is of.</summary>
    public static int NumberOf(string code)
    {
        for (var script = 0; script < Count; script++)
        {
            if (UnicodeScriptData.Codes.AsSpan(4 * script, 4).SequenceEqual(code))
            {
                return script;
            }
        }

        return -1;
    }

    /// <summary>Determines whether a script is one a glyph a character does not write; -1 is none.</summary>
    public static bool NeedsShaping(int script) => script >= 0 && Shaped[script];

    /// <summary>Gives the script of <paramref name="codePoint"/>.</summary>
    /// <param name="codePoint">The code point, 0 or more.</param>
    public static int Of(int codePoint)
    {
        var place = UnicodeScriptData.Starts.BinarySearch(codePoint);
        return UnicodeScriptData.Scripts[place >= 0 ? place : ~place - 1];
    }

    private static bool[] NumbersOf(string codes)
    {
        var numbers = new bool[Count];

        foreach (var code in codes.Split(' '))
        {
            numbers[NumberOf(code)] = true;
        }

        return numbers;
    }

    /// <summary>
    /// Gives the scripts <paramref name="codePoint"/> is used in, in the order of their codes, where Unicode lists them (Script_Extensions);
    /// empty for a character that has its script alone, or that every one shares.
    /// </summary>
    public static ReadOnlySpan<byte> SharedBy(int codePoint)
    {
        var ranges = UnicodeScriptData.Shared;
        var (low, high) = (0, (ranges.Length / 3) - 1);

        while (low <= high)
        {
            var middle = (low + high) >>> 1;

            if (codePoint < ranges[3 * middle])
            {
                high = middle - 1;
            }
            else if (codePoint > ranges[(3 * middle) + 1])
            {
                low = middle + 1;
            }
            else
            {
                var place = ranges[(3 * middle) + 2];
                return UnicodeScriptData.Sets.Slice(place + 1, UnicodeScriptData.Sets[place]);
            }
        }

        return [];
    }
}
