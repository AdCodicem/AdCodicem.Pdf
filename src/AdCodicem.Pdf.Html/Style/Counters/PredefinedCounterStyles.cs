using System.Collections.Frozen;
using System.Diagnostics;
using System.Text;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The counter styles every document has (CSS Counter Styles 3, sections 6 and 7).</summary>
internal static class PredefinedCounterStyles
{
    private const string IdeographicComma = "\u3001";
    private const string Ideographs = "零一二三四五六七八九";

    private static readonly CounterRange Longhand = new(-ChineseSystem.Most, ChineseSystem.Most);

    private static readonly FrozenDictionary<string, CounterStyleRule> Rules = All().ToFrozenDictionary(rule => rule.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Gives a name as styles are found by: in lowercase where it is that of one of these, and as it is where it is not (section 2).</summary>
    /// <param name="name">The name.</param>
    /// <returns>The name to look for.</returns>
    internal static string NameOf(string name) => Find(name)?.Name ?? name;

    /// <summary>Gives the style of a name.</summary>
    /// <param name="name">The name, whatever its case.</param>
    /// <returns>The style; null where none of these has that name.</returns>
    internal static CounterStyleRule? Find(string name) => Ascii.IsValid(name) ? Rules.GetValueOrDefault(name) : null;

    /// <summary>Gives whether no stylesheet may define a style of a name (section 3).</summary>
    /// <param name="name">The name, as <see cref="NameOf"/> gives it.</param>
    /// <returns>Whether it is so.</returns>
    internal static bool IsReserved(string name) => name is CounterStyles.Decimal or "disc" or "circle" or "square" or "disclosure-open" or "disclosure-closed";

    private static IEnumerable<CounterStyleRule> All()
    {
        yield return Digits(CounterStyles.Decimal, '0');
        yield return new ExtendingCounterStyle("decimal-leading-zero", new CounterStyleDetails { Pad = new CounterPad(2, "0") }, CounterStyles.Decimal);

        foreach (var (name, zero) in ((string, char)[])[
            ("arabic-indic", '\u0660'), ("bengali", '\u09E6'), ("cambodian", '\u17E0'), ("devanagari", '\u0966'), ("gujarati", '\u0AE6'), ("gurmukhi", '\u0A66'),
            ("kannada", '\u0CE6'), ("khmer", '\u17E0'), ("lao", '\u0ED0'), ("malayalam", '\u0D66'), ("mongolian", '\u1810'), ("myanmar", '\u1040'), ("oriya", '\u0B66'),
            ("persian", '\u06F0'), ("tamil", '\u0BE6'), ("telugu", '\u0C66'), ("thai", '\u0E50'), ("tibetan", '\u0F20')])
        {
            yield return Digits(name, zero);
        }

        yield return new OwnCounterStyle(
            "cjk-decimal",
            new CounterStyleDetails { Ranges = [CounterRange.NotNegative], Suffix = IdeographicComma },
            new NumericSystem(Letters("〇一二三四五六七八九")));

        foreach (var (name, letters) in ((string, string)[])[
            ("lower-alpha", "abcdefghijklmnopqrstuvwxyz"), ("lower-latin", "abcdefghijklmnopqrstuvwxyz"),
            ("upper-alpha", "ABCDEFGHIJKLMNOPQRSTUVWXYZ"), ("upper-latin", "ABCDEFGHIJKLMNOPQRSTUVWXYZ"),
            ("lower-greek", "αβγδεζηθικλμνξοπρστυφχψω")])
        {
            yield return new OwnCounterStyle(name, new CounterStyleDetails(), new AlphabeticSystem(Letters(letters)));
        }

        foreach (var (name, letters) in ((string, string)[])[
            ("hiragana", "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわゐゑをん"),
            ("hiragana-iroha", "いろはにほへとちりぬるをわかよたれそつねならむうゐのおくやまけふこえてあさきゆめみしゑひもせす"),
            ("katakana", "アイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワヰヱヲン"),
            ("katakana-iroha", "イロハニホヘトチリヌルヲワカヨタレソツネナラムウヰノオクヤマケフコエテアサキユメミシヱヒモセス")])
        {
            yield return new OwnCounterStyle(name, new CounterStyleDetails { Suffix = IdeographicComma }, new AlphabeticSystem(Letters(letters)));
        }

        foreach (var (name, letters) in ((string, string)[])[("cjk-earthly-branch", "子丑寅卯辰巳午未申酉戌亥"), ("cjk-heavenly-stem", "甲乙丙丁戊己庚辛壬癸")])
        {
            yield return new OwnCounterStyle(name, new CounterStyleDetails { Suffix = IdeographicComma }, new FixedSystem(1, Letters(letters)));
        }

        foreach (var (name, symbol) in ((string, string)[])[("disc", "•"), ("circle", "◦"), ("square", "▪"), ("disclosure-open", "▾"), ("disclosure-closed", "▸")])
        {
            yield return new OwnCounterStyle(name, new CounterStyleDetails { Suffix = " " }, new CyclicSystem([symbol]));
        }

        const string Armenian = "ՔՓՒՑՐՏՎՍՌՋՊՉՈՇՆՅՄՃՂՁՀԿԾԽԼԻԺԹԸԷԶԵԴԳԲԱ";
        yield return Additive("armenian", 9999, Weighted(Armenian));
        yield return Additive("upper-armenian", 9999, Weighted(Armenian));
        yield return Additive("lower-armenian", 9999, Weighted("քփւցրտվսռջպչոշնյմճղձհկծխլիժթըէզեդգբա"));
        yield return Additive("georgian", 19_999, [new WeightedSymbol(10_000, "ჵ"), .. Weighted("ჰჯჴხჭწძცჩშყღქფჳტსრჟპოჲნმლკითჱზვედგბა")]);
        yield return Additive("lower-roman", 3999, Roman("m cm d cd c xc l xl x ix v iv i"));
        yield return Additive("upper-roman", 3999, Roman("M CM D CD C XC L XL X IX V IV I"));
        yield return Additive("hebrew", 10_999, [.. Hebrew()]);

        yield return EastAsian("japanese-informal", "〇一二三四五六七八九", "十百千", isOneSaid: false, IdeographicComma, "マイナス", "cjk-decimal");
        yield return EastAsian("japanese-formal", "零壱弐参四伍六七八九", "拾百阡", isOneSaid: true, IdeographicComma, "マイナス", "cjk-decimal");
        yield return EastAsian("korean-hangul-formal", "영일이삼사오육칠팔구", "십백천", isOneSaid: true, ", ", "마이너스 ", CounterStyles.Decimal);
        yield return EastAsian("korean-hanja-informal", Ideographs, "十百千", isOneSaid: false, ", ", "마이너스 ", CounterStyles.Decimal);
        yield return EastAsian("korean-hanja-formal", "零壹貳參四五六七八九", "拾百仟", isOneSaid: true, ", ", "마이너스 ", CounterStyles.Decimal);

        yield return Chinese("simp-chinese-informal", Ideographs, "十百千", isInformal: true, "负");
        yield return Chinese("simp-chinese-formal", "零壹贰叁肆伍陆柒捌玖", "拾佰仟", isInformal: false, "负");
        yield return Chinese("trad-chinese-informal", Ideographs, "十百千", isInformal: true, "負");
        yield return Chinese("trad-chinese-formal", "零壹貳參肆伍陸柒捌玖", "拾佰仟", isInformal: false, "負");
        yield return Chinese("cjk-ideographic", Ideographs, "十百千", isInformal: true, "負");

        yield return new OwnCounterStyle("ethiopic-numeric", new CounterStyleDetails { Suffix = "/ " }, new EthiopicSystem());
    }

    private static string[] Letters(string letters) => [.. letters.Select(letter => letter.ToString())];

    private static OwnCounterStyle Digits(string name, char zero) =>
        new(name, new CounterStyleDetails(), new NumericSystem([.. Enumerable.Range(zero, 10).Select(digit => ((char)digit).ToString())]));

    private static OwnCounterStyle Additive(string name, int most, WeightedSymbol[] symbols) =>
        new(name, new CounterStyleDetails { Ranges = [new CounterRange(1, most)] }, new AdditiveSystem(symbols));

    /// <summary>Gives the weights of letters: 9000, 8000 and so on to 1000, then 900 and so on to 1.</summary>
    private static WeightedSymbol[] Weighted(string letters)
    {
        Debug.Assert(letters.Length == 36, "Nine letters for each of the thousands, the hundreds, the tens and the ones.");

        return [.. letters.Select((letter, index) => new WeightedSymbol((9 - (index % 9)) * (int)Math.Pow(10, 3 - (index / 9)), letter.ToString()))];
    }

    private static WeightedSymbol[] Roman(string symbols) =>
        [.. symbols.Split(' ').Zip([1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1], (symbol, weight) => new WeightedSymbol(weight, symbol))];

    /// <summary>Gives the letters of Hebrew: thousands are those of the ones with a geresh, and 15 and 16 are not written as 10 and what is left, which would spell a name.</summary>
    private static IEnumerable<WeightedSymbol> Hebrew()
    {
        const string Ones = "אבגדהוזחט";
        const char Geresh = '\u05F3';

        yield return new WeightedSymbol(10_000, $"י{Geresh}");

        for (var digit = 9; digit > 0; digit--)
        {
            yield return new WeightedSymbol(digit * 1000, $"{Ones[digit - 1]}{Geresh}");
        }

        foreach (var (weight, symbol) in ((int, string)[])[
            (400, "ת"), (300, "ש"), (200, "ר"), (100, "ק"), (90, "צ"), (80, "פ"), (70, "ע"), (60, "ס"), (50, "נ"), (40, "מ"), (30, "ל"), (20, "כ"),
            (19, "יט"), (18, "יח"), (17, "יז"), (16, "טז"), (15, "טו"), (10, "י")])
        {
            yield return new WeightedSymbol(weight, symbol);
        }

        for (var digit = 9; digit > 0; digit--)
        {
            yield return new WeightedSymbol(digit, Ones[digit - 1].ToString());
        }
    }

    /// <summary>Gives a style of Japanese or Korean, each digit with what it counts, as the additive system has them.</summary>
    private static OwnCounterStyle EastAsian(string name, string digits, string ranks, bool isOneSaid, string suffix, string negative, string fallback)
    {
        List<WeightedSymbol> symbols = [];

        for (var (rank, power) = (3, 1000); rank >= 0; rank--, power /= 10)
        {
            for (var digit = 9; digit > 0; digit--)
            {
                var said = digit == 1 && rank > 0 && !isOneSaid ? "" : digits[digit].ToString();
                symbols.Add(new WeightedSymbol(digit * power, rank > 0 ? said + ranks[rank - 1] : said));
            }
        }

        symbols.Add(new WeightedSymbol(0, digits[..1]));

        return new OwnCounterStyle(name, LonghandDetails(suffix, negative, fallback), new AdditiveSystem([.. symbols]));
    }

    private static OwnCounterStyle Chinese(string name, string digits, string ranks, bool isInformal, string negative) =>
        new(name, LonghandDetails(IdeographicComma, negative, "cjk-decimal"), new ChineseSystem(digits, ranks, isInformal));

    private static CounterStyleDetails LonghandDetails(string suffix, string negative, string fallback) =>
        new() { Ranges = [Longhand], Suffix = suffix, Sign = new CounterSign(negative, string.Empty), Fallback = fallback };
}
