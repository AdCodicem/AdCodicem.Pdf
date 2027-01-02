using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>What the computed style of an element says of the glyphs of its text. Two parts of a text whose fonts are equal are shaped as one.</summary>
internal sealed record TextFont
{
    private TextFont()
    {
    }

    /// <summary>Gets the families, and the weight, the width and the slope asked of them.</summary>
    public required PdfFamilyTextFont Family { get; init; }

    /// <summary>Gets the size, in CSS pixels.</summary>
    public required double Size { get; init; }

    /// <summary>Gets the features, without those of <see cref="CapitalForm"/> nor of <see cref="Position"/>.</summary>
    public required FontFeatures Features { get; init; }

    /// <summary>Gets <c>font-variant-position</c>.</summary>
    public required Keyword Position { get; init; }

    /// <summary>Gets the features of <see cref="Position"/>, with the others; those of <see cref="Features"/> where it is <c>normal</c>.</summary>
    public required FontFeatures PositionFeatures { get; init; }

    /// <summary>Gets what is added between two characters, in CSS pixels.</summary>
    public required double LetterSpacing { get; init; }

    /// <summary>Gets what is added after a space, in CSS pixels.</summary>
    public required double WordSpacing { get; init; }

    /// <summary>Gets what may be imitated where the face lacks it.</summary>
    public required GlyphImitations Allowed { get; init; }

    /// <summary>Gets how <c>font-variant-caps</c> is drawn; null for <c>normal</c>, and for <c>titling-caps</c>, which is among <see cref="Features"/>: nothing imitates it.</summary>
    public required CapitalForm? CapitalForm { get; init; }

    /// <summary>Gives the font of a style.</summary>
    /// <param name="font">What the style says of it.</param>
    /// <param name="isSpread">Whether its letters are spread to fill lines.</param>
    /// <returns>The font.</returns>
    public static TextFont Of(FontGroup font, bool isSpread = false)
    {
        var letterSpacing = SpacingOf(font.LetterSpacing, font.FontSize);
        var settings = new List<FontFeature>();
        AddSettings(font.FontFeatureSettings, settings);
        var style = new List<FontFeature>();
        AddVariants(font, isSpread || letterSpacing != 0, style);

        return new TextFont
        {
            Family = RegisteredFontMeasures.ToTextFont(font),
            Size = font.FontSize,
            Features = With([]),
            CapitalForm = FormOf(font.FontVariantCaps),
            Position = font.FontVariantPosition,
            PositionFeatures = font.FontVariantPosition switch { Keyword.Super => With(["sups"]), Keyword.Sub => With(["subs"]), _ => With([]) },
            LetterSpacing = letterSpacing,
            WordSpacing = SpacingOf(font.WordSpacing, font.FontSize),
            Allowed = Allow(font.FontSynthesisWeight, GlyphImitations.Bold)
                | Allow(font.FontSynthesisStyle, GlyphImitations.Oblique)
                | Allow(font.FontSynthesisSmallCaps, GlyphImitations.SmallCapitals)
                | Allow(font.FontSynthesisPosition, GlyphImitations.Position),
        };

        // What the author sets by its tag has the last word (CSS Fonts 4, 7.2).
        FontFeatures With(ReadOnlySpan<string> tags)
        {
            List<FontFeature> all = [.. style];

            foreach (var tag in tags)
            {
                all.Add(new FontFeature(FontFeature.TagOf(tag), 1));
            }

            return FontFeatures.Of([.. all, .. settings]);
        }

        CapitalForm? FormOf(Keyword capitals) => capitals switch
        {
            Keyword.SmallCaps => new(With(["smcp"]), true, false),
            Keyword.AllSmallCaps => new(With(["smcp", "c2sc"]), true, true),
            Keyword.PetiteCaps => new(With(["pcap"]), true, false, FormOf(Keyword.SmallCaps)),
            Keyword.AllPetiteCaps => new(With(["pcap", "c2pc"]), true, true, FormOf(Keyword.AllSmallCaps)),
            Keyword.Unicase => new(With(["unic"]), false, true, new CapitalForm(With(["c2sc"]), false, true)),
            _ => null,
        };

        static GlyphImitations Allow(Keyword synthesis, GlyphImitations imitation) => synthesis == Keyword.None ? GlyphImitations.None : imitation;
    }

    /// <summary>Gives a spacing, a share being of the size (CSS Text 4, 8).</summary>
    private static double SpacingOf(StyleValue spacing, double size) => spacing switch
    {
        LengthValue length => length.Pixels,
        PercentageValue share => LengthValue.Of(share.Percent * size / 100).Pixels,
        MathValue math => math.PixelsOf(size),
        _ => 0,
    };

    private static void AddVariants(FontGroup font, bool isSpaced, List<FontFeature> features)
    {
        if (font.FontKerning == Keyword.None)
        {
            Add("kern", 0);
        }

        foreach (var ligatures in KeywordsOf(font.FontVariantLigatures))
        {
            switch (ligatures)
            {
                case Keyword.None:
                    Ligatures(0);
                    Add("calt", 0);
                    break;
                case Keyword.CommonLigatures or Keyword.NoCommonLigatures:
                    Add("liga", ligatures == Keyword.CommonLigatures ? 1u : 0);
                    Add("clig", ligatures == Keyword.CommonLigatures ? 1u : 0);
                    break;
                case Keyword.DiscretionaryLigatures or Keyword.NoDiscretionaryLigatures:
                    Add("dlig", ligatures == Keyword.DiscretionaryLigatures ? 1u : 0);
                    break;
                case Keyword.HistoricalLigatures or Keyword.NoHistoricalLigatures:
                    Add("hlig", ligatures == Keyword.HistoricalLigatures ? 1u : 0);
                    break;
                case Keyword.Contextual or Keyword.NoContextual:
                    Add("calt", ligatures == Keyword.Contextual ? 1u : 0);
                    break;
                default:
                    break;
            }
        }

        if (isSpaced)
        {
            // Letters apart are not in one glyph, whatever ligatures the style asks for (CSS Text 4, 8.2).
            Ligatures(0);
        }

        if (font.FontVariantCaps == Keyword.TitlingCaps)
        {
            Add("titl", 1);
        }

        foreach (var variant in KeywordsOf(font.FontVariantNumeric))
        {
            Turn(variant switch
            {
                Keyword.LiningNums => "lnum",
                Keyword.OldstyleNums => "onum",
                Keyword.ProportionalNums => "pnum",
                Keyword.TabularNums => "tnum",
                Keyword.DiagonalFractions => "frac",
                Keyword.StackedFractions => "afrc",
                Keyword.Ordinal => "ordn",
                Keyword.SlashedZero => "zero",
                _ => null,
            });
        }

        foreach (var variant in KeywordsOf(font.FontVariantEastAsian))
        {
            Turn(variant switch
            {
                Keyword.Jis78 => "jp78",
                Keyword.Jis83 => "jp83",
                Keyword.Jis90 => "jp90",
                Keyword.Jis04 => "jp04",
                Keyword.Simplified => "smpl",
                Keyword.Traditional => "trad",
                Keyword.FullWidth => "fwid",
                Keyword.ProportionalWidth => "pwid",
                Keyword.Ruby => "ruby",
                _ => null,
            });
        }

        void Ligatures(uint value)
        {
            Add("liga", value);
            Add("clig", value);
            Add("dlig", value);
            Add("hlig", value);
        }

        void Turn(string? tag)
        {
            if (tag is not null)
            {
                Add(tag, 1);
            }
        }

        void Add(string tag, uint value) => features.Add(new FontFeature(FontFeature.TagOf(tag), value));
    }

    /// <summary>Gives the keywords of a value that is one or several.</summary>
    private static List<Keyword> KeywordsOf(StyleValue value)
    {
        if (value is not ListValue list)
        {
            return value is KeywordValue { Keyword: var keyword } ? [keyword] : [];
        }

        var keywords = new List<Keyword>();

        foreach (var item in list.Items)
        {
            keywords.AddRange(KeywordsOf(item));
        }

        return keywords;
    }

    /// <summary>Adds the features of <c>font-feature-settings</c>, whose computed value has a number for each.</summary>
    private static void AddSettings(StyleValue settings, List<FontFeature> features)
    {
        switch (settings)
        {
            case ListValue { Separator: ListSeparator.Comma } list:
                foreach (var item in list.Items)
                {
                    AddSettings(item, features);
                }

                break;
            case ListValue { Items: [StringValue { Text: var tag }, NumberValue { Number: var number }] }:
                features.Add(new FontFeature(FontFeature.TagOf(tag), (uint)Math.Min(number, uint.MaxValue)));
                break;
            default:
                break;
        }
    }
}
