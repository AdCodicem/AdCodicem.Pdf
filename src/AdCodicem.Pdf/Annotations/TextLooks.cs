using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Registry;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the styles of a text ask for, all of its parts together, to tell what one style they are all drawn in does not honor.</summary>
/// <remarks>
/// Of each property it keeps the extremes the parts ask for, never the parts: a text drawn in one style honors them all only where it honors both, and what
/// is kept is as little for a text of a million parts as for one.
/// </remarks>
/// <param name="fonts">The fonts the text is drawn with.</param>
internal sealed class TextLooks(Lazy<PdfFontRegistry> fonts)
{
    /// <summary>How far two sizes are that say the same: Acrobat rounds those of its styles to a tenth of a point, and not that of the default appearance.</summary>
    private const double SameSize = 0.0501;

    /// <summary>How far two amounts of a color are, in 255ths, that say the same: Acrobat writes one color with a step more or less in each of its styles.</summary>
    private const int SameAmount = 1;

    private readonly Extremes[] _amounts = [new(), new(), new()];
    private readonly Extremes _size = new();
    private readonly Extremes _weight = new();
    private readonly Extremes _slant = new();
    private readonly Extremes _alignment = new();

    /// <summary>The faces each part's family may be drawn in, those all parts have; null where none names a family.</summary>
    private List<RegisteredFont>? _faces;
    private bool _asksMore;
    private bool _asksHeight;

    /// <summary>The styles whose families were added: each part of a text may have those of what is around it, and looking them up costs far more than its markup.</summary>
    private readonly HashSet<DefaultStyle> _namers = new(ReferenceEqualityComparer.Instance);

    /// <summary>Adds what a part of the text is asked to look like.</summary>
    public void Add(DefaultStyle style)
    {
        _asksMore |= style.AsksMore;
        _asksHeight |= style.AsksHeight;

        if (style.Size is { } size)
        {
            _size.Add(size);
        }

        if (style.Weight is { } weight)
        {
            _weight.Add(weight.Value);
        }

        if (style.Slope is { } slope)
        {
            _slant.Add(slope == PdfFontSlope.Upright ? 0 : 1);
        }

        if (style.Alignment is { } alignment)
        {
            _alignment.Add((int)alignment);
        }

        if (style.Color is { } color)
        {
            var (red, green, blue) = FreeTextFormat.BytesOf(color);
            _amounts[0].Add(red);
            _amounts[1].Add(green);
            _amounts[2].Add(blue);
        }

        if (style.Families.Count > 0 && _namers.Add(style.Namer))
        {
            var faces = FacesOf(style.Families);
            _ = _faces is null ? 0 : faces.RemoveAll(face => !_faces.Contains(face));
            _faces = faces;
        }
    }

    /// <summary>Gives what a text drawn in <paramref name="style"/>, whose font is <paramref name="font"/>, does not honor.</summary>
    public TextLook MissedBy(PdfTextStyle style, PdfFamilyTextFont font, PdfTextAlignment alignment)
    {
        var (red, green, blue) = FreeTextFormat.BytesOf(style.Color);
        return Where(_faces is not null && !(fonts.Value.FirstOf(font.Families[0]) is { } face && _faces.Contains(face)), TextLook.Font)
            | Where(!_size.AreNear(style.Size, SameSize), TextLook.Size)
            | Where(!_weight.AreNear(font.Weight.Value, 0), TextLook.Weight)
            | Where(!_slant.AreNear(font.Slope == PdfFontSlope.Upright ? 0 : 1, 0), TextLook.Slant)
            | Where(!_amounts[0].AreNear(red, SameAmount) || !_amounts[1].AreNear(green, SameAmount) || !_amounts[2].AreNear(blue, SameAmount), TextLook.Color)
            | Where(!_alignment.AreNear((int)alignment, 0), TextLook.Alignment)
            | Where(_asksHeight, TextLook.Height)
            | Where(_asksMore, TextLook.Other);

        static TextLook Where(bool isMissed, TextLook look) => isMissed ? look : TextLook.None;
    }

    /// <summary>Gives the faces that honor <paramref name="families"/>: those of the first a font registered answers to, by its name or by the generic one it says.</summary>
    private List<RegisteredFont> FacesOf(IReadOnlyList<PdfFontFamily> families)
    {
        var faces = new List<RegisteredFont>(2);

        for (var i = 0; i < families.Count && faces.Count == 0; i++)
        {
            Take(families[i]);

            if (StandardFamilies.Of(families[i]) is { } generic)
            {
                Take(generic);
            }
        }

        return faces;

        void Take(PdfFontFamily family)
        {
            if (fonts.Value.FirstOf(family) is { } face)
            {
                faces.Add(face);
            }
        }
    }

    /// <summary>The least and the most of what was added; near to anything where nothing was.</summary>
    private sealed class Extremes
    {
        private double _least = double.PositiveInfinity;
        private double _most = double.NegativeInfinity;

        public void Add(double number)
        {
            _least = Math.Min(_least, number);
            _most = Math.Max(_most, number);
        }

        public bool AreNear(double number, double distance) => _least >= number - distance && _most <= number + distance;
    }
}
