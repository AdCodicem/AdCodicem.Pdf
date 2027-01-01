using System.Collections.Frozen;
using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// The colors of a system's user interface (CSS Color 4, section 6.2 and appendix A; CSS Color 3, section 4.5), which are those of a light page whatever the
/// system: Word writes the borders of what it exports in <c>windowtext</c>.
/// </summary>
internal static class SystemColors
{
    private static readonly FrozenDictionary<string, ColorValue> Colors = new Dictionary<string, ColorValue>
    {
        ["accentcolor"] = new(0, 117, 255),
        ["accentcolortext"] = new(255, 255, 255),
        ["activetext"] = new(255, 0, 0),
        ["buttonborder"] = new(0, 0, 0),
        ["buttonface"] = new(239, 239, 239),
        ["buttontext"] = new(0, 0, 0),
        ["canvas"] = new(255, 255, 255),
        ["canvastext"] = new(0, 0, 0),
        ["field"] = new(255, 255, 255),
        ["fieldtext"] = new(0, 0, 0),
        ["graytext"] = new(128, 128, 128),
        ["highlight"] = new(0, 65, 198, 0.8),
        ["highlighttext"] = new(255, 255, 255),
        ["linktext"] = new(0, 0, 238),
        ["mark"] = new(255, 255, 0),
        ["marktext"] = new(0, 0, 0),
        ["selecteditem"] = new(25, 103, 210),
        ["selecteditemtext"] = new(255, 255, 255),
        ["visitedtext"] = new(85, 26, 139),
        ["activeborder"] = new(0, 0, 0),
        ["activecaption"] = new(255, 255, 255),
        ["appworkspace"] = new(255, 255, 255),
        ["background"] = new(255, 255, 255),
        ["buttonhighlight"] = new(239, 239, 239),
        ["buttonshadow"] = new(239, 239, 239),
        ["captiontext"] = new(0, 0, 0),
        ["inactiveborder"] = new(0, 0, 0),
        ["inactivecaption"] = new(255, 255, 255),
        ["inactivecaptiontext"] = new(128, 128, 128),
        ["infobackground"] = new(255, 255, 255),
        ["infotext"] = new(0, 0, 0),
        ["menu"] = new(255, 255, 255),
        ["menutext"] = new(0, 0, 0),
        ["scrollbar"] = new(255, 255, 255),
        ["threeddarkshadow"] = new(0, 0, 0),
        ["threedface"] = new(239, 239, 239),
        ["threedhighlight"] = new(0, 0, 0),
        ["threedlightshadow"] = new(0, 0, 0),
        ["threedshadow"] = new(0, 0, 0),
        ["window"] = new(255, 255, 255),
        ["windowframe"] = new(0, 0, 0),
        ["windowtext"] = new(0, 0, 0),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, ColorValue>.AlternateLookup<ReadOnlySpan<char>> Names = Colors.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Finds the color a name is, the case of ASCII letters aside.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="token">The name.</param>
    /// <returns>The color; null where it is none.</returns>
    internal static ColorValue? Find(CssTokenList tokens, in CssToken token) =>
        tokens.TryDecode(token, stackalloc char[CssTokenList.NameLength], out var name) && Ascii.IsValid(name) && Names.TryGetValue(name, out var color) ? color : null;
}
