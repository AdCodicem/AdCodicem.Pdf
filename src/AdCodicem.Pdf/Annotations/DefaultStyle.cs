using System.Buffers;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the default style of a free text (<c>/DS</c>, ISO 32000-2, 12.7.4.4) says of its words, in the properties of CSS 2 the standard lists.</summary>
/// <remarks>
/// It is read in one pass, the string's own length a bound on everything it does, and leniently, as producers write it: the parts of a <c>font</c> in any
/// order, a size without a unit in points.
/// </remarks>
internal sealed class DefaultStyle
{
    /// <summary>
    /// How many families are looked for, and how long the name of one is, as ISO 32000-1's Annex C holds a name to: the others are passed over. A style may
    /// name more, and no caller needs them: what is not drawn in a font it asks for is reported, and no producer known names more than three.
    /// </summary>
    private const int MostFamilies = 8;
    private const int LongestFamily = 127;

    /// <summary>The colors CSS 2 names.</summary>
    private static readonly Dictionary<string, int> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["aqua"] = 0x00FFFF,
        ["black"] = 0x000000,
        ["blue"] = 0x0000FF,
        ["fuchsia"] = 0xFF00FF,
        ["gray"] = 0x808080,
        ["green"] = 0x008000,
        ["lime"] = 0x00FF00,
        ["maroon"] = 0x800000,
        ["navy"] = 0x000080,
        ["olive"] = 0x808000,
        ["orange"] = 0xFFA500,
        ["purple"] = 0x800080,
        ["red"] = 0xFF0000,
        ["silver"] = 0xC0C0C0,
        ["teal"] = 0x008080,
        ["white"] = 0xFFFFFF,
        ["yellow"] = 0xFFFF00,
    };

    /// <summary>What a number is written with, before its unit.</summary>
    private static readonly SearchValues<char> InNumbers = SearchValues.Create("+-.0123456789");

    /// <summary>Filled as it is replaced, never after: a style read over this one has it too.</summary>
    private List<PdfFontFamily> _families = [];

    private DefaultStyle() => Namer = this;

    /// <summary>Gets the size; null where it says none.</summary>
    public PdfLength? Size { get; private set; }

    /// <summary>Gets the weight; null where it says none.</summary>
    public PdfFontWeight? Weight { get; private set; }

    /// <summary>Gets whether the letters lean; null where it does not say.</summary>
    public PdfFontSlope? Slope { get; private set; }

    /// <summary>Gets the families, the preferred one first; none where it names none.</summary>
    public IReadOnlyList<PdfFontFamily> Families => _families;

    /// <summary>Gets the style that named the families: itself, or one around it they come from.</summary>
    public DefaultStyle Namer { get; private set; }

    /// <summary>Gets the color, a gray one where its amounts are alike; null where it says none.</summary>
    public PdfColor? Color { get; private set; }

    /// <summary>Gets the alignment; null where it says none.</summary>
    public PdfTextAlignment? Alignment { get; private set; }

    /// <summary>Gets a value indicating whether it says how high a line is, which the font is to tell.</summary>
    public bool AsksHeight { get; private set; }

    /// <summary>Gets a value indicating whether it says more than the other properties do: another property that changes the text, or a value not read.</summary>
    public bool AsksMore { get; private set; }

    /// <summary>Reads <paramref name="text"/>.</summary>
    /// <param name="text">The properties.</param>
    /// <param name="around">What is so of what it does not say: the style of the element around its own, in a rich text.</param>
    public static DefaultStyle Read(ReadOnlySpan<char> text, DefaultStyle? around = null)
    {
        var style = (DefaultStyle?)around?.MemberwiseClone() ?? new DefaultStyle();

        while (!text.IsEmpty)
        {
            var declaration = Next(ref text, ';');
            var colon = declaration.IndexOf(':');

            if (colon >= 0)
            {
                style.Take(declaration[..colon].TrimEnd(), declaration[(colon + 1)..].TrimStart());
            }
            else
            {
                style.AsksMore |= !declaration.IsEmpty;
            }
        }

        return style;
    }

    private void Take(ReadOnlySpan<char> property, ReadOnlySpan<char> value)
    {
        if (Is(property, "font"))
        {
            TakeFont(value);
        }
        else if (Is(property, "font-family"))
        {
            TakeFamilies(value);
        }
        else if (Is(property, "font-size"))
        {
            Size = SizeOf(value) ?? More(Size);
        }
        else if (Is(property, "font-weight"))
        {
            Weight = Is(value, "normal") ? PdfFontWeight.Regular : WeightOf(value) ?? More(Weight);
        }
        else if (Is(property, "font-style"))
        {
            Slope = Is(value, "normal") ? PdfFontSlope.Upright : SlopeOf(value) ?? More(Slope);
        }
        else if (Is(property, "color"))
        {
            Color = ColorOf(value) ?? More(Color);
        }
        else if (Is(property, "text-align"))
        {
            Alignment = Is(value, "left") ? PdfTextAlignment.Left
                : Is(value, "center") ? PdfTextAlignment.Center
                : Is(value, "right") ? PdfTextAlignment.Right
                : More(Alignment);
        }
        else if (Is(property, "line-height"))
        {
            AsksHeight = !ChangesNothing(value);
        }
        else
        {
            // A property of one program alone says nothing to the others.
            AsksMore |= !property.StartsWith('-') && !property.StartsWith("xfa-", StringComparison.OrdinalIgnoreCase) && !ChangesNothing(value)
                && !(Is(value, "top") && (Is(property, "vertical-align") || Is(property, "text-valign")));
        }
    }

    /// <summary>Notes that something said is not read, and gives <paramref name="known"/>, what was said before it.</summary>
    private T More<T>(T known)
    {
        AsksMore = true;
        return known;
    }

    /// <summary>Reads a <c>font</c>, which says anew all its parts do: one without a weight or a slant is regular, or upright.</summary>
    private void TakeFont(ReadOnlySpan<char> value)
    {
        (Size, Weight, Slope, _families, Namer) = (null, null, PdfFontSlope.Upright, [], this);
        var family = ReadOnlySpan<char>.Empty;
        var start = 0;

        for (var at = 0; at < value.Length;)
        {
            var length = LengthOfWord(value[at..]);
            var word = value.Slice(at, length);

            if (char.IsWhiteSpace(word[0]))
            {
                at++;
                continue;
            }

            if (word[0] is ',' or '\'' or '"' || TakesPart(word))
            {
                TakeFamily(family);
                family = [];

                if (word[0] is '\'' or '"')
                {
                    TakeFamily(word);
                }
            }
            else
            {
                // A family of several words goes from the first to the last, spaces included.
                start = family.IsEmpty ? at : start;
                family = value[start..(at + length)];
            }

            at += length;
        }

        TakeFamily(family);
        Weight ??= PdfFontWeight.Regular;
    }

    /// <summary>Takes a word of a <c>font</c> that is not of a family's name; false for one that is.</summary>
    private bool TakesPart(ReadOnlySpan<char> word)
    {
        if (Is(word, "normal"))
        {
            return true;
        }

        if (SlopeOf(word) is { } slope)
        {
            Slope = slope;
            return true;
        }

        if (WeightOf(word) is { } weight && (!char.IsAsciiDigit(word[0]) || (weight % 100 == 0 && Weight is null)))
        {
            Weight = weight;
            return true;
        }

        if (!char.IsAsciiDigit(word[0]) && word[0] is not ('.' or '-' or '+' or '/'))
        {
            return false;
        }

        // The size, then the height of a line after a bar.
        var bar = word.IndexOf('/');
        AsksHeight = bar >= 0 && !Is(word[(bar + 1)..], "normal");
        var size = bar < 0 ? word : word[..bar];

        if (!size.IsEmpty)
        {
            Size = (Size is null ? SizeOf(size) : null) ?? More(Size);
        }

        return true;
    }

    private void TakeFamilies(ReadOnlySpan<char> value)
    {
        (_families, Namer) = ([], this);

        while (!value.IsEmpty)
        {
            TakeFamily(Next(ref value, ','));
        }
    }

    private void TakeFamily(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || _families.Count == MostFamilies)
        {
            return;
        }

        var said = name.Length > LongestFamily ? null : name[0] is not ('\'' or '"') ? name.ToString() : name.Length > 1 && name[^1] == name[0] ? Unescaped(name[1..^1]) : null;

        if (said is not null && PdfFontFamily.TryCreate(said, out var family))
        {
            _families.Add(family);
        }
        else
        {
            AsksMore = true;
        }
    }

    private static string Unescaped(ReadOnlySpan<char> quoted)
    {
        var name = new StringBuilder(quoted.Length);

        for (var i = 0; i < quoted.Length; i++)
        {
            i += quoted[i] == '\\' && i + 1 < quoted.Length ? 1 : 0;
            _ = name.Append(quoted[i]);
        }

        return name.ToString();
    }

    private static PdfFontWeight? WeightOf(ReadOnlySpan<char> value) =>
        Is(value, "bold") || Is(value, "bolder") ? PdfFontWeight.Bold
            : Is(value, "lighter") ? PdfFontWeight.Thin
            : int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && PdfFontWeight.TryCreate(number, out var weight) ? weight
            : null;

    private static PdfFontSlope? SlopeOf(ReadOnlySpan<char> value) =>
        Is(value, "italic") ? PdfFontSlope.Italic : Is(value, "oblique") ? PdfFontSlope.Oblique : null;

    /// <summary>Reads a length, of a unit that is one whatever the text around it, or in points; null for any other.</summary>
    private static PdfLength? SizeOf(ReadOnlySpan<char> value)
    {
        var end = value.IndexOfAnyExcept(InNumbers);
        var unit = end < 0 ? [] : value[end..];
        double? points = unit.IsEmpty || Is(unit, "pt") ? 1
            : Is(unit, "px") ? 0.75
            : Is(unit, "pc") ? 12
            : Is(unit, "in") ? 72
            : Is(unit, "cm") ? 72 / 2.54
            : Is(unit, "mm") ? 72 / 25.4
            : null;
        return NumberOf(value[..(value.Length - unit.Length)]) is { } number && PdfLength.TryCreate(number * points ?? 0, out var size) ? size : null;
    }

    private static PdfColor? ColorOf(ReadOnlySpan<char> value)
    {
        if (value.StartsWith('#'))
        {
            return int.TryParse(value[1..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var digits)
                ? value.Length switch
                {
                    4 => ColorOf((digits >> 8) * 0x11, ((digits >> 4) & 0xF) * 0x11, (digits & 0xF) * 0x11),
                    7 => ColorOf(digits >> 16, (digits >> 8) & 0xFF, digits & 0xFF),
                    _ => null,
                }
                : null;
        }

        if (value.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && value.EndsWith(')'))
        {
            var amounts = value[4..^1];
            return AmountOf(Next(ref amounts, ',')) is { } red && AmountOf(Next(ref amounts, ',')) is { } green && AmountOf(Next(ref amounts, ',')) is { } blue && amounts.IsEmpty
                ? ColorOf(red, green, blue)
                : null;
        }

        return Named.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(value, out var named) ? ColorOf(named >> 16, (named >> 8) & 0xFF, named & 0xFF) : null;

        static double? AmountOf(ReadOnlySpan<char> amount) =>
            amount.EndsWith('%') ? NumberOf(amount[..^1]) * 2.55 : NumberOf(amount);

        static PdfColor ColorOf(double red, double green, double blue)
        {
            var (r, g, b) = (Math.Clamp(red / 255, 0, 1), Math.Clamp(green / 255, 0, 1), Math.Clamp(blue / 255, 0, 1));
            return r == g && g == b ? new PdfGrayColor(r) : new PdfRgbColor(r, g, b);
        }
    }

    private static double? NumberOf(ReadOnlySpan<char> value) =>
        double.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : null;

    /// <summary>Tells whether a property says what is so without it, such as a decoration that is <c>none</c> or margins of 0.</summary>
    private static bool ChangesNothing(ReadOnlySpan<char> value)
    {
        while (!value.IsEmpty)
        {
            var word = Next(ref value, ' ');
            var end = word.IndexOfAnyExcept(InNumbers);

            if (!word.IsEmpty && !Is(word, "normal") && !Is(word, "regular") && !Is(word, "none") && !Is(word, "auto")
                && !Is(word, "baseline") && !Is(word, "ltr") && !Is(word, "transparent") && NumberOf(end < 0 ? word : word[..end]) is not 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives what comes before <paramref name="separator"/>, spaces apart, and moves past it: one within quotes is none.</summary>
    private static ReadOnlySpan<char> Next(ref ReadOnlySpan<char> text, char separator)
    {
        var at = 0;

        while (at < text.Length && text[at] != separator)
        {
            at += text[at] is '\'' or '"' ? LengthOfWord(text[at..]) : 1;
        }

        var part = text[..at].Trim();
        text = at < text.Length ? text[(at + 1)..] : [];
        return part;
    }

    /// <summary>Gives how long the word <paramref name="text"/> starts with is: what is within quotes, one space or comma, or what comes before one of them.</summary>
    private static int LengthOfWord(ReadOnlySpan<char> text)
    {
        if (text[0] is '\'' or '"')
        {
            var at = 1;

            while (at < text.Length && text[at] != text[0])
            {
                at += text[at] == '\\' ? 2 : 1;
            }

            return Math.Min(at + 1, text.Length);
        }

        var end = 0;

        while (end < text.Length && text[end] is not (',' or '\'' or '"') && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        return Math.Max(end, 1);
    }

    private static bool Is(ReadOnlySpan<char> value, ReadOnlySpan<char> keyword) => value.Equals(keyword, StringComparison.OrdinalIgnoreCase);
}
