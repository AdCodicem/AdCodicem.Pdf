using System.Collections.Frozen;
using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>A unit, as CSS Values 4 gives them (sections 6 and 7): what it measures, and how many of the canonical unit it is.</summary>
/// <param name="Kind">What it measures.</param>
/// <param name="Factor">How many pixels, degrees, seconds or dots per pixel it is; for a relative unit, how many of <paramref name="Relative"/>.</param>
/// <param name="Relative">What a length is relative to; null where it is relative to nothing.</param>
internal readonly record struct CssUnit(NumericKind Kind, double Factor, LengthUnit? Relative = null)
{
    private static readonly FrozenDictionary<string, CssUnit> Units = new Dictionary<string, CssUnit>
    {
        ["px"] = new(NumericKind.Length, 1),
        ["pt"] = new(NumericKind.Length, 4.0 / 3),
        ["pc"] = new(NumericKind.Length, 16),
        ["in"] = new(NumericKind.Length, 96),
        ["cm"] = new(NumericKind.Length, 96 / 2.54),
        ["mm"] = new(NumericKind.Length, 96 / 25.4),
        ["q"] = new(NumericKind.Length, 96 / 101.6),
        ["em"] = new(NumericKind.Length, 1, LengthUnit.Em),
        ["rem"] = new(NumericKind.Length, 1, LengthUnit.Rem),
        ["ex"] = new(NumericKind.Length, 1, LengthUnit.Ex),
        ["rex"] = new(NumericKind.Length, 1, LengthUnit.Rex),
        ["ch"] = new(NumericKind.Length, 1, LengthUnit.Ch),
        ["rch"] = new(NumericKind.Length, 1, LengthUnit.Rch),
        ["cap"] = new(NumericKind.Length, 1, LengthUnit.Cap),
        ["rcap"] = new(NumericKind.Length, 1, LengthUnit.Rcap),
        ["ic"] = new(NumericKind.Length, 1, LengthUnit.Ic),
        ["ric"] = new(NumericKind.Length, 1, LengthUnit.Ric),
        ["lh"] = new(NumericKind.Length, 1, LengthUnit.Lh),
        ["rlh"] = new(NumericKind.Length, 1, LengthUnit.Rlh),

        // A page has one size: its small, large and dynamic viewports are the same. Writing is horizontal: vi is vw, and vb vh.
        ["vw"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["svw"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["lvw"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["dvw"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["vi"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["svi"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["lvi"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["dvi"] = new(NumericKind.Length, 1, LengthUnit.Vw),
        ["vh"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["svh"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["lvh"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["dvh"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["vb"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["svb"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["lvb"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["dvb"] = new(NumericKind.Length, 1, LengthUnit.Vh),
        ["vmin"] = new(NumericKind.Length, 1, LengthUnit.Vmin),
        ["svmin"] = new(NumericKind.Length, 1, LengthUnit.Vmin),
        ["lvmin"] = new(NumericKind.Length, 1, LengthUnit.Vmin),
        ["dvmin"] = new(NumericKind.Length, 1, LengthUnit.Vmin),
        ["vmax"] = new(NumericKind.Length, 1, LengthUnit.Vmax),
        ["svmax"] = new(NumericKind.Length, 1, LengthUnit.Vmax),
        ["lvmax"] = new(NumericKind.Length, 1, LengthUnit.Vmax),
        ["dvmax"] = new(NumericKind.Length, 1, LengthUnit.Vmax),

        ["deg"] = new(NumericKind.Angle, 1),
        ["grad"] = new(NumericKind.Angle, 0.9),
        ["rad"] = new(NumericKind.Angle, 180 / Math.PI),
        ["turn"] = new(NumericKind.Angle, 360),
        ["s"] = new(NumericKind.Time, 1),
        ["ms"] = new(NumericKind.Time, 0.001),
        ["dppx"] = new(NumericKind.Resolution, 1),
        ["x"] = new(NumericKind.Resolution, 1),
        ["dpi"] = new(NumericKind.Resolution, 1.0 / 96),
        ["dpcm"] = new(NumericKind.Resolution, 2.54 / 96),
        ["fr"] = new(NumericKind.Flex, 1),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, CssUnit>.AlternateLookup<ReadOnlySpan<char>> Names = Units.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Finds the unit of a dimension.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="token">The dimension.</param>
    /// <param name="unit">The unit.</param>
    /// <returns>Whether there is one of that name.</returns>
    internal static bool TryFind(CssTokenList tokens, in CssToken token, out CssUnit unit) => tokens.TryDecode(token, stackalloc char[CssTokenList.NameLength], out var name) & TryFind(name, out unit);

    /// <summary>Finds a unit, the case of ASCII letters aside.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="unit">The unit.</param>
    /// <returns>Whether there is one of that name.</returns>
    internal static bool TryFind(ReadOnlySpan<char> name, out CssUnit unit)
    {
        unit = default;

        return Ascii.IsValid(name) && Names.TryGetValue(name, out unit);
    }
}
