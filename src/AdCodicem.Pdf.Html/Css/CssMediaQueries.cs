using System.Collections.Frozen;
using System.Text;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>Answers media queries for printed pages (Media Queries 4, and the preferences of Media Queries 5).</summary>
/// <remarks>
/// A length, a resolution or a number computed by <c>calc()</c> is not known here: what asks it is as an unknown feature. Lengths are compared at 1/64 of a
/// pixel, as they are laid out: an A4 page is then 210 mm wide, which its size in points is not to the last decimal.
/// </remarks>
/// <param name="media">The pages.</param>
internal sealed class CssMediaQueries(CssMedia media) : CssConditionReader
{
    /// <summary>The size of text where nothing sets it, to which a query's relative units relate (section 1.3).</summary>
    private const double InitialFontSize = 16;

    private const double Lengths = 64;

    private const string PixelRatio = "-webkit-device-pixel-ratio";

    private static readonly FrozenDictionary<string, KeywordFeature> Keywords = new Dictionary<string, KeywordFeature>
    {
        ["orientation"] = new("portrait landscape", "portrait"),
        ["update"] = new("none slow fast", "none"),
        ["overflow-block"] = new("none scroll paged", "paged"),
        ["overflow-inline"] = new("none scroll", "none"),
        ["color-gamut"] = new("srgb p3 rec2020", "srgb"),
        ["pointer"] = new("none coarse fine", "none"),
        ["any-pointer"] = new("none coarse fine", "none"),
        ["hover"] = new("none hover", "none"),
        ["any-hover"] = new("none hover", "none"),

        // A page is not scanned: neither answer is true (section 2.4, a concept the device has not).
        ["scan"] = new("interlace progressive", "none"),
        ["prefers-color-scheme"] = new("light dark", "light"),
        ["prefers-reduced-motion"] = new("no-preference reduce", "no-preference"),
        ["prefers-reduced-transparency"] = new("no-preference reduce", "no-preference"),
        ["prefers-reduced-data"] = new("no-preference reduce", "no-preference"),
        ["prefers-contrast"] = new("no-preference less more custom", "no-preference"),
        ["forced-colors"] = new("none active", "none"),
        ["inverted-colors"] = new("none inverted", "none"),
        ["scripting"] = new("none initial-only enabled", "none"),
        ["dynamic-range"] = new("standard high", "standard"),
        ["video-dynamic-range"] = new("standard high", "standard"),
        ["display-mode"] = new("application fullscreen standalone minimal-ui browser picture-in-picture", "browser"),
        ["environment-blending"] = new("opaque additive subtractive", "opaque"),
        ["nav-controls"] = new("none back", "none"),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private enum Quantity
    {
        Length,
        Ratio,
        Resolution,
        Integer,
        Number,
        Flag,
    }

    private enum Comparison
    {
        Less,
        LessOrEqual,
        Equal,
        GreaterOrEqual,
        Greater,
    }

    /// <inheritdoc/>
    protected override CssTruth AnswerToUnreadable => CssTruth.Unknown;

    /// <summary>Gives whether one of a list of queries matches, or the list is empty (section 2.1).</summary>
    /// <param name="values">The list.</param>
    /// <returns>Whether what it conditions applies.</returns>
    internal bool Match(CssComponentValues values)
    {
        values.PassWhiteSpace();
        var matches = values.IsEmpty;

        while (!matches && !values.IsEmpty)
        {
            matches = MatchQuery(values.ReadToComma());
        }

        return matches;
    }

    /// <summary>Gives whether one of a list of queries matches, or the list is empty.</summary>
    /// <param name="text">The list, as the <c>media</c> attribute has it.</param>
    /// <returns>Whether what it conditions applies.</returns>
    internal bool Match(string text)
    {
        using var tokens = CssTokenList.Read(text);
        return Match(new CssComponentValues(tokens, 0, tokens.Count));
    }

    /// <summary>Gives whether a query matches. One that does not read is <c>not all</c>, and so is one whose answer is unknown (section 3.2).</summary>
    private bool MatchQuery(CssComponentValues query)
    {
        query.PassWhiteSpace();
        var start = query;
        var isNot = IsKeyword(query, "not");

        if (isNot || IsKeyword(query, "only"))
        {
            query.Pass();
            query.PassWhiteSpace();
        }

        if (query.Kind != CssTokenKind.Ident)
        {
            return Read(start) == CssTruth.True;
        }

        if (IsKeyword(query, "not") || IsKeyword(query, "only") || IsKeyword(query, "and") || IsKeyword(query, "or") || IsKeyword(query, "layer"))
        {
            return false;
        }

        var answer = IsKeyword(query, "print") || IsKeyword(query, "all") ? CssTruth.True : CssTruth.False;
        query.Pass();
        query.PassWhiteSpace();

        if (!query.IsEmpty)
        {
            if (!IsKeyword(query, "and"))
            {
                return false;
            }

            query.Pass();

            if (Read(query, allowsOr: false) is not { } condition)
            {
                return false;
            }

            answer = condition < answer ? condition : answer;
        }

        return answer == (isNot ? CssTruth.False : CssTruth.True);
    }

    /// <inheritdoc/>
    protected override CssTruth Answer(CssComponentValues values)
    {
        if (values.Kind == CssTokenKind.Function)
        {
            return CssTruth.Unknown;
        }

        // What is between the comparisons: a name and a value, or a name between two values.
        var rest = values.Inside;
        var first = ReadToComparison(ref rest, out var comparison);

        if (comparison is null)
        {
            return AnswerWithoutComparison(first);
        }

        var second = ReadToComparison(ref rest, out var other);

        if (other is null)
        {
            var isNamed = RangeOf(first) is not null;
            return isNamed ? Compare(RangeOf(first), comparison.Value, second) : Compare(RangeOf(second), Turned(comparison.Value), first);
        }

        var third = ReadToComparison(ref rest, out var more);

        // 1px < width < 2px: the same way twice (section 3, mf-range).
        if (more is not null || comparison == Comparison.Equal || other == Comparison.Equal || comparison < Comparison.Equal != other < Comparison.Equal)
        {
            return CssTruth.Unknown;
        }

        var (from, to) = (Compare(RangeOf(second), Turned(comparison.Value), first), Compare(RangeOf(second), other.Value, third));
        return from == CssTruth.Unknown || to == CssTruth.Unknown ? CssTruth.Unknown : from < to ? from : to;
    }

    private static CssComponentValues ReadToComparison(ref CssComponentValues values, out Comparison? comparison)
    {
        values.PassWhiteSpace();
        var start = values.Position;

        while (!values.IsEmpty && !(values.Kind == CssTokenKind.Delim && values.Current.Delim is '<' or '>' or '='))
        {
            values.Pass();
        }

        var read = new CssComponentValues(values.Tokens, start, values.Position);
        comparison = null;

        if (!values.IsEmpty)
        {
            var sign = values.Current.Delim;
            values.Pass();
            var isOrEqual = sign != '=' && values.Kind == CssTokenKind.Delim && values.Current.Delim == '=';

            if (isOrEqual)
            {
                values.Pass();
            }

            comparison = sign switch
            {
                '<' => isOrEqual ? Comparison.LessOrEqual : Comparison.Less,
                '>' => isOrEqual ? Comparison.GreaterOrEqual : Comparison.Greater,
                _ => Comparison.Equal,
            };
        }

        return read;
    }

    /// <summary>Answers a name alone, or a name, a colon and a value.</summary>
    private CssTruth AnswerWithoutComparison(CssComponentValues values)
    {
        if (values.Kind != CssTokenKind.Ident || LowercaseOf(values) is not { } name)
        {
            return CssTruth.Unknown;
        }

        values.Pass();
        values.PassWhiteSpace();
        var isNameAlone = values.IsEmpty;

        if (!isNameAlone && values.Kind != CssTokenKind.Colon)
        {
            return CssTruth.Unknown;
        }

        if (Keywords.TryGetValue(name, out var keyword))
        {
            return isNameAlone ? TruthOf(ActualOf(name, keyword) is not ("none" or "no-preference")) : AnswerKeyword(name, keyword, values);
        }

        // WebKit puts the comparison within the name, and a page for every browser must still be read (Compatibility Standard, section 3.2).
        var (comparison, compared) = name switch
        {
            "-webkit-min-device-pixel-ratio" => (Comparison.GreaterOrEqual, PixelRatio),
            "-webkit-max-device-pixel-ratio" => (Comparison.LessOrEqual, PixelRatio),
            ['m', 'i', 'n', '-', not '-', ..] => (Comparison.GreaterOrEqual, name["min-".Length..]),
            ['m', 'a', 'x', '-', not '-', ..] => (Comparison.LessOrEqual, name["max-".Length..]),
            _ => (Comparison.Equal, name),
        };
        var range = RangeOf(compared);

        if (comparison != Comparison.Equal && (isNameAlone || range is not { Quantity: not Quantity.Flag }))
        {
            return CssTruth.Unknown;
        }

        if (isNameAlone)
        {
            return range is { } feature ? TruthOf(feature.Actual != 0) : CssTruth.Unknown;
        }

        values.Pass();
        return Compare(range, comparison, values);
    }

    private CssTruth AnswerKeyword(string name, KeywordFeature feature, CssComponentValues values)
    {
        values.Pass();

        if (!values.TryReadOnly(out var only) || only.Kind != CssTokenKind.Ident || LowercaseOf(only) is not { } value)
        {
            return CssTruth.Unknown;
        }

        foreach (var range in feature.Values.AsSpan().Split(' '))
        {
            if (feature.Values.AsSpan(range).SequenceEqual(value))
            {
                return TruthOf(value == ActualOf(name, feature));
            }
        }

        return CssTruth.Unknown;
    }

    private string ActualOf(string name, KeywordFeature feature) => name == "orientation" && media.Width > media.Height ? "landscape" : feature.Actual;

    private RangeFeature? RangeOf(CssComponentValues values) =>
        values.TryReadOnly(out var name) && name.Kind == CssTokenKind.Ident && LowercaseOf(name) is { } text && RangeOf(text) is { Quantity: not Quantity.Flag } feature ? feature : null;

    private RangeFeature? RangeOf(string name) => name switch
    {
        "width" or "device-width" => new RangeFeature(Quantity.Length, Math.Round(media.Width * Lengths)),
        "height" or "device-height" => new RangeFeature(Quantity.Length, Math.Round(media.Height * Lengths)),
        "aspect-ratio" or "device-aspect-ratio" => new RangeFeature(Quantity.Ratio, Math.Round(media.Width * Lengths), media.Height * Lengths),
        "resolution" => new RangeFeature(Quantity.Resolution, media.Resolution),
        "color" => new RangeFeature(Quantity.Integer, 8),
        "color-index" or "monochrome" => new RangeFeature(Quantity.Integer, 0),
        PixelRatio => new RangeFeature(Quantity.Number, media.Resolution / 96),
        "-webkit-transform-3d" => new RangeFeature(Quantity.Flag, 1),
        "grid" => new RangeFeature(Quantity.Flag, 0),
        _ => null,
    };

    private static CssTruth Compare(RangeFeature? feature, Comparison comparison, CssComponentValues values)
    {
        if (feature is not { } range || ValueOf(range.Quantity, values) is not { } value)
        {
            return CssTruth.Unknown;
        }

        // A width, as the page's own is, so that 210/297 is the ratio of an A4 page.
        value = range.Quantity == Quantity.Ratio ? Math.Round(value * range.Height) : value;

        return TruthOf(comparison switch
        {
            Comparison.Less => range.Actual < value,
            Comparison.LessOrEqual => range.Actual <= value,
            Comparison.Equal => range.Actual == value,
            Comparison.GreaterOrEqual => range.Actual >= value,
            Comparison.Greater => range.Actual > value,
            _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
        });
    }

    /// <summary>Gives a value in the unit the feature's own is in; null where it is none of its kind.</summary>
    private static double? ValueOf(Quantity quantity, CssComponentValues values)
    {
        if (quantity == Quantity.Ratio)
        {
            return RatioOf(values);
        }

        if (!values.TryReadOnly(out var only))
        {
            return null;
        }

        var (tokens, token) = (only.Tokens, only.Current);

        return (quantity, token.Kind) switch
        {
            (Quantity.Length, CssTokenKind.Dimension) => LengthOf(tokens, token) is { } length ? Math.Round(length * Lengths) : null,
            (Quantity.Length, CssTokenKind.Number) when token.Number == 0 => 0,
            (Quantity.Resolution, CssTokenKind.Dimension) => ResolutionOf(tokens, token),
            (Quantity.Resolution, CssTokenKind.Ident) when tokens.ValueIsKeyword(token, "infinite") => double.PositiveInfinity,
            (Quantity.Integer, CssTokenKind.Number) when token.IsInteger => token.Number,
            (Quantity.Number, CssTokenKind.Number) => token.Number,
            (Quantity.Flag, CssTokenKind.Number) when token.IsInteger && token.Number is 0 or 1 => token.Number,
            _ => null,
        };
    }

    /// <summary>Reads a ratio: two numbers, or one over 1 (CSS Values 4, section 5.7).</summary>
    private static double? RatioOf(CssComponentValues values)
    {
        if (!TryReadPositive(ref values, out var width))
        {
            return null;
        }

        var height = 1.0;

        if (!values.IsEmpty)
        {
            var isDivided = values.Current.IsDelim('/');
            values.Pass();

            if (!isDivided || !TryReadPositive(ref values, out height) || !values.IsEmpty)
            {
                return null;
            }
        }

        return width / height;
    }

    private static bool TryReadPositive(ref CssComponentValues values, out double number)
    {
        values.PassWhiteSpace();
        number = values.Kind == CssTokenKind.Number ? values.Current.Number : -1;

        if (number < 0)
        {
            return false;
        }

        values.Pass();
        values.PassWhiteSpace();
        return true;
    }

    private static double? LengthOf(CssTokenList tokens, in CssToken token)
    {
        var number = token.Number;

        return LowercaseOf(tokens, token) switch
        {
            "px" => number,
            "in" => number * 96,
            "cm" => number * 96 / 2.54,
            "mm" => number * 96 / 25.4,
            "q" => number * 96 / 101.6,
            "pt" => number * 96 / 72,
            "pc" => number * 16,
            "em" or "rem" => number * InitialFontSize,
            "ex" or "ch" => number * InitialFontSize / 2,
            _ => null,
        };
    }

    private static double? ResolutionOf(CssTokenList tokens, in CssToken token) => LowercaseOf(tokens, token) switch
    {
        "dpi" => token.Number,
        "dppx" or "x" => token.Number * 96,
        "dpcm" => token.Number * 2.54,
        _ => null,
    };

    private static string? LowercaseOf(CssComponentValues values) => LowercaseOf(values.Tokens, values.Current);

    /// <summary>Gives a name or a unit in lowercase; null where it has a letter none known here has.</summary>
    private static string? LowercaseOf(CssTokenList tokens, in CssToken token)
    {
        var value = tokens.ValueOf(token);
        return Ascii.IsValid(value) ? value.ToLowerInvariant() : null;
    }

    private static Comparison Turned(Comparison comparison) => Comparison.Greater - (int)comparison;

    private static CssTruth TruthOf(bool holds) => holds ? CssTruth.True : CssTruth.False;

    /// <summary>A feature whose values are keywords.</summary>
    /// <param name="Values">The keywords it may be asked with, separated by spaces.</param>
    /// <param name="Actual">The one that is true of a page.</param>
    private sealed record KeywordFeature(string Values, string Actual);

    /// <summary>A feature that is a number.</summary>
    /// <param name="Quantity">What it counts.</param>
    /// <param name="Actual">What it is for the pages; the width, for a ratio.</param>
    /// <param name="Height">The height, for a ratio; 0 for what is none.</param>
    private readonly record struct RangeFeature(Quantity Quantity, double Actual, double Height = 0);
}
